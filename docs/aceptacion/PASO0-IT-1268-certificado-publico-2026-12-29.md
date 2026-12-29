# Paso 0 de IT-1268: certificado público servido por Kestrel (prueba técnica)

Acta de la prueba pedida en `docs/iteraciones/IT-1268.md`, «Paso 0». Hecha el 2026-12-29 sobre `main` en `98ead1179`. No cambia código de producto. No es aceptación de Ortega.

## 1. Resultado

| Punto | Resultado | En una línea |
|---|---|---|
| 1. Emisor solo por el 80, con Kestrel en el 443 | **PASA** | Obtiene y renueva; ninguna conexión al 443 falló durante las renovaciones |
| 2a. Kestrel toma el `servidor.pfx` nuevo sin reiniciar | **PASA** | La conexión siguiente ya lo recibe (menos de 0.5 s); mismo proceso |
| 2b. Kestrel entrega la cadena con el intermedio | **NO PASA con el servidor de hoy** | Entrega solo la hoja. Con el cambio de §4, ensayado aparte, **pasa** |
| 3. Reconocimiento del equipo por su certificado (ADR-018) | **PASA** | Igual antes y después de renovar, con y sin el cambio |

Los puntos 1 y 3 pasan: **no hay que volver al diseño**. El 2b exige cambiar el servidor en los dos archivos que la ficha ya reserva para ese caso.

## 2. Método

- **Servidor real:** `Anfitrion.Sucursal` compilado en Release, en modo Production, con todos sus módulos y migraciones, sobre MySQL 8.4. Datos ficticios. Configuración con las mismas variables que escribe `instalar.sh`.
- **Emisor:** Caddy 2.11.9, el binario fijado en `descargas-central.txt` (suma comprobada), con la validación por el 443 desactivada (`tls-alpn`).
- **ACME de prueba:** Pebble, en la misma red. Certificados de 240 segundos, para ver renovaciones reales en minutos.
- **Un solo equipo simulado:** emisor (puerto 80) y Kestrel (puerto 443) en el mismo contenedor. Cada uno con su usuario sin privilegios y solo `CAP_NET_BIND_SERVICE`.
- **Conversión:** un guion de root, cada 5 segundos. Comprueba que llave y certificado son pareja, arma el PFX con hoja e intermedio (`root:servicio`, 640) y lo cambia con `mv`.
- **PC:** otro contenedor, con `openssl` y `curl`. Confía solo en la raíz. Abre conexiones nuevas sin parar.
- **Aislamiento:** red de Docker interna, sin salida a internet. No se tocó nada de Windows. Todas las llaves se generaron al correr y se borraron con los contenedores.

## 3. Mediciones

### Punto 1: emisión y renovación por el 80

| Prueba | Medición |
|---|---|
| Servidor de hoy | 568 vueltas de la PC (conexiones nuevas) y 1 renovación en medio: 568 respuestas 200 de la salud, sin contar la validez de la cadena (ver 2b) |
| Servidor con el cambio de §4 | 780 vueltas y 2 renovaciones: 780 respuestas 200, todas con la cadena validada |
| Puerto 80 con un sitio que responde 404 | `/` y `/api/v1/core/salud` dan 404: no sale la aplicación ni la API |
| Puerto 80 sin sitio en Caddy | 200 de 200 intentos rechazados, uno cada 0.8 s. El puerto solo se abre durante la validación, y aun así emite y renueva |
| Emisor sin red 3 minutos | La renovación falla y Kestrel sigue con el vigente. Al volver la red, renovó solo en 66 s |
| Certificado ya vencido | Kestrel **sigue sirviendo el vencido** y las PC lo rechazan. Solo lo dice el registro de Caddy |

**Un caso no se recuperó solo.** Al reiniciar Pebble se perdieron sus cuentas; Caddy no renovó en los 2.5 minutos siguientes y hubo que reiniciarlo. Es propio de un ACME que guarda todo en memoria, pero muestra que hace falta vigilar el vencimiento (§5).

### Punto 2: conversión, recarga y cadena

| Caso, con el servidor de hoy | Certificados que entrega | Una PC que solo tiene la raíz |
|---|---|---|
| PFX con hoja e intermedio | 1 | **Falla** (`unable to verify the first certificate`) |
| Igual, y la hoja trae la dirección del intermedio (AIA), alcanzable | 2 | Pasa |
| Igual, con esa dirección inalcanzable | 1 | **Falla** |
| Intermedio copiado al almacén del usuario del servicio | 2 | Pasa |

- **Riesgo de una prueba engañosa.** Si la hoja trae AIA, .NET descarga el intermedio y todo parece bien. Lo bajó **una vez por conexión**: 12 descargas en 12 conexiones. Depender de eso ata cada conexión a un servidor externo. Los certificados de Let's Encrypt suelen traer AIA (no comprobado aquí), así que una prueba con uno real podría pasar sin el arreglo. **La prueba de CA-34 debe usar una hoja sin AIA o cortar esa salida.**
- **Recarga:** convertido a las 22:22:56.8 y servido a las 22:22:57.3, con el mismo proceso.
- **Cambio de raíz e intermedio:** con el ensayo de §4, Kestrel también los tomó sin reiniciar.
- **De local a público no recarga en caliente.** Con uno de 730 días en uso, rechazó el de 90: «el certificado nuevo no vence después del vigente». Hay que reiniciar el servicio en ese paso.

### Punto 3: identidad del equipo (ADR-018)

PC con certificado propio autoafirmado, activada con `codigo-primera-pc` y `POST /syn/activacion/equipo`:

| Prueba | Equipo registrado | Sin certificado | Certificado ajeno |
|---|---|---|---|
| Activar con el código | 201 | rechazado (`syn.activacion.no_valida`) | no probado |
| `GET /syn/equipo` | autorizado (TLS 1.3 y 1.2) | `sin-certificado` | `no-reconocida` |
| Abrir sesión | abre | rechazada (`dispositivo_no_autorizado`) | rechazada (ídem) |
| Usar un token válido | 200 | rechazado (ídem) | rechazado (ídem) |

- Con el cambio de §4 y la cadena validada, el resultado fue el mismo antes y después de renovar. La activación solo se corrió con el servidor de hoy.
- Una conexión abierta antes de renovar siguió sirviendo: 20 peticiones con sesión, 20 respuestas 200, sin reconectar, con una renovación en medio.
- El servidor no anuncia autoridades al pedir el certificado, así que pasar a un certificado público no descarta el del equipo.

## 4. Cambios de servidor que exige

En `src/backend/Anfitrion.Sucursal/Web/`, ya reservados en la ficha:

1. **`CertificadoDelServidor.cs`:** leer el PFX completo y guardar, junto a la hoja, un `SslStreamCertificateContext` creado con sus intermedios y `offline: true` (sin descargas). Se cambia en cada recarga.
2. **`ServidorWeb.cs`:** entregar ese contexto en cada conexión con `OnAuthenticate`, en lugar de `ServerCertificateSelector`, que solo admite la hoja. No sirve `ServerCertificateChain`: es fijo y no seguiría una renovación con otro intermedio.

Se ensayó en una copia temporal, ya borrada. Con un PFX como el de hoy (hoja y autoridad local) el modo `local` siguió igual: un certificado entregado y cadena válida. **No se corrieron las pruebas del producto sobre el ensayo**, ni se probó el certificado por huella del almacén de Windows, que pasa por el mismo código.

**Alternativa sin tocar el servidor:** copiar el intermedio al almacén del usuario del servicio. Funcionó al arrancar. No se recomienda: agrega otro archivo que mantener al día, y no se probó si un intermedio nuevo se toma sin reiniciar.

## 5. Lo que la iteración debe considerar

1. **Aviso amarillo del certificado.** Se enciende a 30 días (`Respaldo.cs:71`, módulo CORE, **fuera de la reserva**). Uno de 90 días que se renueva al faltar un tercio queda justo en ese límite: el aviso podría salir en cada ciclo normal. Lo decide el coordinador.
2. **Vigilar el vencimiento.** CA-34 pide avisar si la renovación falla, y hoy Kestrel no dice nada. La tarea de root debe fallar de forma visible cuando queden pocos días.
3. **Puerto 80.** Se recomienda Caddy sin sitio: cerrado salvo al validar.
4. **Paso de local a público:** reiniciar el servicio después de instalar el certificado.

## 6. Lo que no se pudo comprobar

- Let's Encrypt real, ni sus límites, plazos o cadena: se excluyó todo emisor de internet.
- Los plazos reales de renovación. Con 240 segundos y revisión cada 5 se comprobó el mecanismo, no el calendario.
- Edge o Chrome en Windows y la política que elige el certificado del equipo. La PC fue `curl` y `openssl`, con llave en archivo y no en TPM.
- `systemd`, el cortafuegos, IPv6 y `instalar.sh`: son de la iteración. Las tareas se simularon con procesos.
- La aplicación web (`wwwroot`): se probó la API.
- El paquete autocontenido: se usó el mismo código sobre el entorno .NET 10.0.16 instalado.
