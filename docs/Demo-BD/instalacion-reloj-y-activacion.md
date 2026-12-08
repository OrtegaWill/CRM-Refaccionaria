# Instalación actual, punto del reloj y activación de la PC del generador (D0, IT-442)

Auditoría de `origin/main` `a4feac35`. Rutas: `B/` = `refaccionarias-platform/src/backend/`, `I/` = `refaccionarias-platform/instalador/`.

## 1. Cómo se instala hoy (SPEC-INS-001; detalle en `I/LEEME.md`)

- Paquete `plataforma-<versión>-{linux-x64.tar.gz|win-x64.zip}` armado con `I/comun/empaquetar.sh` (servidor autocontenido,
  `wwwroot/`, `migraciones/`, guiones, `VERSION`, `HUELLA` de `I/comun/huella.sh`, catálogos del SAT opcionales). Sin secretos.
- `I/linux/instalar.sh` · `I/windows/instalar.ps1`: valida, genera contraseñas, instala o prepara MySQL 8.4 (base y dos cuentas:
  `plataforma_app` para operar, `plataforma_mig` para migrar), autoridad local y certificado, servicio en «solo verificar»,
  `comando migrar`, `comando primera-configuracion`, arranque, salud por HTTPS, muestra la **contraseña temporal del administrador**
  (48 h, una vez) y llama a `codigo-primera-pc` (8 dígitos, 15 min, un uso). Ni la contraseña ni el código van al registro.
- Parámetros: `--sucursal-nombre`, `--sucursal-codigo`, `--direccion`, `--puerto` (443), `--mysql instalar|existente`,
  `--organizacion`, `--razon-social`, `--identificador-fiscal`, `--zona-horaria`, `--precios-con-impuesto`, `--moneda`,
  `--admin-nombre-acceso`, `--admin-nombre`, `--primera-pc-nombre`, `--primera-pc-tipo`, `--carpeta` (`/opt/plataforma` ·
  `C:\Plataforma`), `--nombre-servicio`, `--base-datos` (`plataforma`), `--mysql-anfitrion`, `--mysql-puerto`,
  `--mysql-admin-usuario`, `--confirmo-base-con-datos`, `--renovar-autoridad`, `--emitir-codigo`, `--respaldo-*`.
- Base con datos (SPEC-INS-001 §5.1): vacía sigue; de otra aplicación u otra sucursal se niega; de **esta** sucursal (mismo código
  e identificador fiscal) solo con `--confirmo-base-con-datos` y con respaldo previo.
- Otros guiones: `respaldo`, `restaurar` (respaldo cifrado con la clave de recuperación; exige base vacía y carpeta nueva),
  `confiar-pc`, `desinstalar`. `comando.sh|ps1 <comando>` corre el ejecutable del servidor sin red.
- Primera PC: `codigo-primera-pc --nombre <n> --tipo <caja|mostrador|almacen|administracion|taller> [--sucursal <código>] [--confirmar]`.
  Usuarios adicionales: por la aplicación (`POST /core/usuarios`, contraseña temporal generada por el servidor).

### Dónde cabe la variante «demostración» sin tocar producción
- **No se modifica** ningún archivo de `I/linux`, `I/windows`, `I/comun` ni el servidor. La variante vive en una carpeta nueva
  `I/demo/` que **envuelve** al instalador real: lo llama con parámetros DEMO fijos (carpeta, servicio, puerto y base propios,
  base con prefijo `demo_`) y después sustituye la base por la precargada usando los comandos existentes (`migrar`,
  `verificar-datos`, `codigo-primera-pc --confirmar`). Diseño completo en SPEC-DEMO-001 §7.
- El paquete DEMO = paquete normal (mismo `empaquetar.sh`, sin cambios) + carpeta `demo/` (base, manifiesto, preparador,
  guiones). Se arma fuera del repositorio.

## 2. Autorización de equipos vigente (verificada contra el código)

`docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md` coincide con `origin/main` en lo comprobado:
rutas de `RutasDeDispositivos.cs:29-37` y `RutasDeActivacion.cs:31-33`; JWK P-256 y firma IEEE P1363
(`Sincronizacion.Dominio/ClavePublica.cs`); identidad en IndexedDB `plataforma-pc`/`identidad`
(`F/bibliotecas/nucleo/dispositivo/almacen-identidad.ts`); terminal de token fijo solo en `Development` y `Pruebas`
(`AnfitrionSucursal.cs:54-58`). **Esta tarea no cambia nada de la autorización** (Ortega la suspendió).

## 3. El punto del reloj

### 3.1 Qué existe
- `B/Compartido/IReloj.cs`: `IReloj { DateTimeOffset Ahora }` y `RelojSistema` (`DateTimeOffset.UtcNow`). Registrado con
  `AddSingleton<IReloj, RelojSistema>()` en `B/Anfitrion.Sucursal/AnfitrionSucursal.cs:46`.
- No hay configuración, variable de entorno ni ruta que lo cambie. Las pruebas de integración lo sustituyen sin tocar el
  producto: `WebApplicationFactory<Program>` registra después su `RelojAjustable` (`B/Pruebas/Integracion/Core/EscenarioDeSesion.cs:145-173`;
  `Program` es `public partial` justamente para eso, `B/Anfitrion.Sucursal/Program.cs`).

### 3.2 Veredicto: **viable sin tocar código productivo**
Un anfitrión de generación (proyecto de herramienta nuevo, fuera del paquete de producción) levanta el servidor real en proceso con
`WebApplicationFactory<Program>`, sustituye **solo** `IReloj` por un reloj que el generador avanza, y habla con las rutas reales por
HTTP en memoria: canal, sesión, permisos, idempotencia, bitácora y eventos son los de producción. Es la misma técnica que ya usan
las pruebas. Condiciones:
1. Compilación **Release** (en Debug se registra el simulador fiscal y el candado 2 impide arrancar fuera de Development/Pruebas).
2. Entorno distinto de `Development` y `Pruebas` (propuesta: `Demo`): sin terminal de token fijo; la PC del generador se activa con
   el mecanismo vigente (§4).
3. Generación **cronológica desde el primer día**: también la primera configuración, los usuarios y el catálogo se crean con el
   reloj en el día 0 (si no, los datos maestros quedarían fechados después de las ventas que los usan, y los identificadores
   UUIDv7 de `GeneradorIdentificador`, que toman la hora de `IReloj`, saldrían fuera de orden).
4. Cada día simulado: abrir turnos, operar, arquear, cortar y cerrar antes de avanzar (regla `pos.turno.de_dia_anterior`).

### 3.3 Qué campos dependen del reloj y cuáles no
| Dato | Origen | ¿Se puede fechar atrás con el reloj del generador? |
|---|---|---|
| `creado_en`, `actualizado_en`, `abierto_en`, `cerrado_en`, fechas de autorización, vencimientos, sesiones, desafíos, idempotencia | `IReloj.Ahora` | Sí |
| `ven_documento.fecha_local`, `fin_documento_cobrar.fecha_documento` y `vence`, días de cancelación y devolución, «hoy» de CRM y REP | `IZonaDeLaSucursal.FechaLocalAsync(IReloj.Ahora)` | Sí (zona de la empresa) |
| Identificadores (UUIDv7) | `GeneradorIdentificador(IReloj)` | Sí |
| `com` `fechaDocumento`/`vence`, `fin` `fechaPago`, `cat` `vigenteDesde` | Cuerpo de la petición | Sí (el generador los manda coherentes; `fechaPago` no puede ser posterior al «hoy» del reloj) |
| `core_bitacora.creado_en` de entidades de CORE y SYN guardadas por `InterceptorDeBitacora` (usuarios, roles, asignaciones, PCs) y de `Autorizaciones` «solicitar», SYN envío y revisión | `EscritorDeBitacora` sin `ahora` → `DateTime.UtcNow` (`B/Compartido/Datos/EscritorDeBitacora.cs:61`) | **No**: quedan con la fecha real de generación. Limitación documentada; el validador la tolera |
| `creado_en` de semillas de migración (`UTC_TIMESTAMP(3)`: monedas, formas de pago, parámetros, «Público en general») y fecha de aplicación de migraciones | MySQL y la fecha real | **No**: fecha real de generación. Son catálogos de sistema |
| Cadencia de tareas de fondo (INV verificación, SYN latido, FIS y CRM esperas) | `DateTimeOffset.UtcNow`/`Task.Delay` | No aplica: solo programan; su lógica usa `IReloj`. Se apagan por configuración donde existe (`Plataforma:Fiscal:TareasProgramadas`, `Plataforma:Crm:TareasProgramadas`); las de INV y FIN: pendiente de verificar en D1 |

### 3.4 Riesgos y límites del veredicto
- La historia termina en la **fecha de generación**: si la demo se instala semanas después, el último día con movimiento es
  anterior a «hoy» (los reportes de «hoy» salen vacíos). Mitigación: regenerar por versión (§9 del encargo). Decisión DEMO-D3.
- `WebApplicationFactory` vive en `Microsoft.AspNetCore.Mvc.Testing` (ya en `Directory.Packages.props`), paquete de pruebas en una
  herramienta: no entra al paquete de producción. Las reglas de Arquitectura podrían objetar un proyecto nuevo: D1 lo comprueba
  primero y, si hace falta tocar una prueba de Arquitectura, se detiene y avisa.
- HTTPS en el anfitrión en memoria fuera de `Pruebas` (`ServidorWeb.ConfigurarHttps`): pendiente de verificar en el humo de D1.
- Las tareas periódicas leen el reloj simulado: una vuelta podría ejecutarse con la fecha simulada (vencer cotizaciones, avisos de
  vencidos). Es comportamiento real del producto en esa fecha; el validador lo trata como dato válido.

### 3.5 Alternativas si el veredicto fallara en D1 (no recomendadas)
| Alternativa | Riesgo |
|---|---|
| Reloj por configuración en el producto (`Plataforma:Reloj:Desfase`) | Cambia código productivo (prohibido por el encargo §3); un error de configuración fecharía operación real. Requiere Ortega |
| `libfaketime` sobre el servidor real publicado | Afecta TLS, certificados y temporizadores; no funciona igual en Windows; frágil con el SDK |
| Historia sin fechas pasadas (todo «hoy») | No cumple 75 días; reportes por periodo sin sentido |
| INSERT por SQL en tablas de operación | **Prohibido** (encargo §3, BR-INV-001) |

## 4. Cómo se activa la PC del generador con el mecanismo vigente

Dentro del anfitrión de generación, con el reloj en el día 0:
1. `migrar` sobre la base `demo_*` vacía (servicio del ejecutable, como el comando).
2. `PrimeraConfiguracion` (servicio de aplicación que usa el comando `primera-configuracion`) con los datos DEMO; devuelve la
   contraseña temporal del administrador, que solo vive en memoria.
3. `GenerarCodigoDeLaPrimeraPc` (el del comando `codigo-primera-pc`) con nombre `GENERADOR DEMO`, tipo `administracion`.
4. El generador crea un par ECDSA P-256 **en memoria** (`System.Security.Cryptography.ECDsa`, nunca escrito a disco) y llama
   `POST /api/v1/syn/activacion` con `codigo` y `clavePublica {kty:"EC", crv:"P-256", x, y}` (base64url).
5. Cada inicio de sesión: `POST /syn/desafios` → firma del desafío (SHA-256, IEEE P1363, base64url) → `POST /core/sesiones`
   con `dispositivo {id, desafio, firma}`; luego `X-Dispositivo` y `Authorization` en cada petición. Primera vez:
   `POST /core/sesiones/contrasena` con una contraseña aleatoria en memoria.
6. Las PCs de los cajeros DEMO (`Caja 1`, `Caja 2`, `Mostrador`) se dan de alta con `POST /syn/dispositivos` y su código, y se
   activan igual, cada una con su par en memoria. Al terminar, las llaves privadas se descartan: ninguna PC del paquete puede
   operar sin activarse de nuevo en la máquina de la demo (`codigo-primera-pc --confirmar`, §7 de SPEC-DEMO-001).
Si el mecanismo de autorización cambia después, solo cambian los pasos 3 a 6 (adaptador del generador), no los datos.
