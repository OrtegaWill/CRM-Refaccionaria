# Ceremonia de llaves de licencias

Procedimiento para crear, usar, rotar y recuperar las llaves que firman las licencias (IT-1140). No contiene llaves, frases ni datos reales, y ninguno debe agregarse.

- Exigen este procedimiento: [SPEC-SYN-004](../08-specifications/administracion/SPEC-SYN-004-licencias.md) §6, §10, §11, §14 (T2 y N7); [ADR-016](../04-architecture/adr/ADR-016-terminal-con-par-de-claves.md) (ECDSA P-256).
- Las rutas de código son de `refaccionarias-platform/src/backend/`; los números de línea, los de `main` al escribir (2026-12-27).
- **Estado: todavía no se puede ejecutar.** La herramienta `licencias …` es de IT-1142 y la carga de la llave en el central es de IT-1144. Aquí los comandos se citan como los define `docs/iteraciones/IT-1142.md`; antes del primer uso se comparan con lo construido. Las preguntas de §10 se contestan antes de la ceremonia real.

## 0. Qué se crea

| Llave | Firma | Dónde vive la privada | La pública |
|---|---|---|---|
| Raíz | Llaves de emisión y lista de anuladas | Fuera de línea, nunca en un servidor | En `Plataforma:Licencias:RaicesPublicas` (`Modulos/Core/Core.Aplicacion/Licencias/OpcionesDeLicencia.cs:15`) |
| Raíz de reserva | Lo mismo que la raíz | Fuera de línea | En la misma lista (el código la llama «principal y reserva», `:14`) |
| Emisión | Licencias | En el central, fuera de la base | Dentro del documento que firma la raíz y que viaja en cada licencia |

Formato que ya exige el verificador y que no se cambia (`Modulos/Core/Core.Dominio/Licencias/VerificadorDeLicencia.cs:44-45`):

- llave de emisión: `{ formato, llaveId, publica, desde, hasta }`, pública en SPKI base64, firmado por una raíz;
- anuladas: `{ formato, llaves: [llaveId] }`, firmado por una raíz;
- firmas ECDSA P-256 con SHA-256 en formato P1363; los valores del archivo, en base64url.

Basta que **cualquiera** de las raíces configuradas verifique la firma (`VerificadorDeLicencia.cs:151`): la reserva tiene el mismo poder que la principal y se protege igual.

## 1. Papeles (SPEC §11 y §14 N7)

| Papel | Quién | Hace |
|---|---|---|
| Custodio de la raíz | **Pendiente de Ortega (N7, pregunta P1)** | Ejecuta la ceremonia y guarda los medios y las frases |
| Testigo | **Pendiente de Ortega (P2)** | Revisa cada paso y firma el acta; no conoce las frases |
| Operador del central | **Pendiente de Ortega (P2)** | Recibe la llave de emisión y la configura; nunca recibe nada de la raíz |

Ningún agente de desarrollo participa en una ceremonia real ni ve su material.

## 2. Equipo fuera de línea y medios (SPEC §11)

- [ ] Equipo sin red: cable desconectado, Wi-Fi y Bluetooth apagados, desde antes de generar la primera llave.
- [ ] Sin sincronización de carpetas a la nube ni copias automáticas sobre la carpeta de trabajo.
- [ ] La herramienta se lleva compilada desde un commit anotado en el acta.
- [ ] La carpeta de salida queda **fuera de cualquier repositorio git** (IT-1142 se niega a escribir dentro de uno y a sobrescribir un archivo).
- [ ] Dos medios cifrados para las raíces, guardados en **lugares distintos** (§11). Los lugares: **pendiente de Ortega (N7, P1)**.
- [ ] Un medio aparte para llevar al central. A ese medio no se copia ninguna raíz.

## 3. Generar la raíz y la reserva (SPEC §6 y §14 T2)

1. `licencias generar-raiz --salida DIR` para la principal.
2. `licencias generar-raiz --salida DIR2`, en otra carpeta, para la reserva. **Las dos se crean en la misma ceremonia:** la reserva solo sirve si su pública ya está configurada cuando se pierda la principal (§10).
3. La herramienta pide una frase y escribe la privada cifrada (PKCS#8 cifrado). Una frase distinta por llave; no se escriben en el mismo medio que la llave. Dónde se guardan las frases: P3.
4. Imprime solo la pública (SPKI base64). Se anota en el acta, con su huella SHA-256, y se usa para `RaicesPublicas:0` (principal) y `RaicesPublicas:1` (reserva). Una pública que no se pueda leer o no sea P-256 se ignora sin error (`VerificadorDeLicencia.cs:54-59`): se comprueba con la prueba de §8.
5. Copiar las privadas cifradas a los dos medios, comprobar que ambos se leen y borrar las carpetas de trabajo.

## 4. Firmar la llave de emisión (SPEC §6 y §10, fila 2)

`licencias firmar-emision --raiz ARCH --llave-id ID --desde F --hasta F --salida DIR` genera el par de emisión y su cadena firmada.

- [ ] `ID` nuevo cada vez y nunca reutilizado: la anulación es por `llaveId` (`VerificadorDeLicencia.cs:115`).
- [ ] `desde` y `hasta`: **pendiente de Ortega (P4)**. No hay valor por omisión.
- [ ] Una fecha sin hora se lee como las 00:00 UTC (`VerificadorDeLicencia.cs:298`): revisar que `hasta` cubra lo que se quiere.
- [ ] Frase distinta de las de las raíces, porque esta sí se entrega al central.
- [ ] Anotar en el acta `llaveId`, `desde`, `hasta` y huella de la pública.

Qué hace la vigencia: la licencia se acepta solo si su `emitidaEn` cae entre `desde` y `hasta` (`VerificadorDeLicencia.cs:131`). Al vencer la llave, lo ya firmado dentro del plazo sigue valiendo (§10). `emitidaEn` lo escribe quien firma, así que **el vencimiento no protege contra un robo**: quien tenga la llave puede fechar hacia atrás. Contra el robo, solo la anulación (§6).

## 5. Entregar al central (SPEC §11, fila 2)

Se entrega **solo** la privada de emisión (cifrada) y su cadena firmada, y la lista de anuladas si existe. Claves que define `docs/iteraciones/IT-1144.md`, bajo `Plataforma:Licencias:Emision`:

| Clave | Contenido |
|---|---|
| `ArchivoDeLlave` | Ruta de la privada de emisión, PKCS#8 cifrado |
| `Frase` | De un secreto del sistema o variable de entorno; nunca en un `appsettings` del repositorio |
| `ArchivoDeCadena` | El `{ documento, firma }` que firmó la raíz |
| `ArchivoDeAnuladas` | Opcional |

El central necesita además `Plataforma:Licencias:RaicesPublicas` para comprobar la cadena. Nada de esto va en la base, en el repositorio ni en la integración continua.

- [ ] Archivos legibles solo por la cuenta del servicio.
- [ ] Reiniciar el central (IT-1144 carga la llave al arrancar) y comprobar en el registro del arranque que la emisión quedó disponible. Si algo no cuadra, el central arranca igual y solo la emisión queda apagada.
- [ ] Borrar el medio de traslado.

Las sucursales reciben **solo** las dos raíces públicas en `RaicesPublicas`; sin ellas, instalar una licencia responde 422 (`OpcionesDeLicencia.cs:7-8`). Cómo llegan a cada sucursal: P5.

## 6. Rotar y anular (SPEC §6)

**Rotación periódica** (cada cuánto: P4):

1. Antes de que venza `hasta`, repetir §4 con un `llaveId` nuevo.
2. Entregar al central (§5) y destruir la privada anterior.
3. La anterior **no se anula**: anularla deja sin validez las licencias que firmó.

**Por robo o sospecha** (sin actualizar sucursales, §6):

1. Sacar del central la llave comprometida. La emisión queda apagada.
2. En el equipo fuera de línea, emitir una llave nueva (§4).
3. `licencias firmar-anuladas --raiz ARCH --llaves ID,ID --salida ARCH`, con **todas** las anuladas de la historia, no solo la nueva. La lista se conserva junto a las raíces.
4. Entregar al central la llave nueva, su cadena y la lista (§5).
5. **Volver a emitir la licencia de cada organización** con la llave nueva y con la lista dentro, e instalarla en cada sucursal.

Por qué el paso 5 es obligatorio:

- la lista solo llega a una sucursal **dentro de un archivo de licencia** (`VerificadorDeLicencia.cs:103-113`); la que no reciba uno sigue aceptando la llave robada;
- las licencias que firmó la llave anulada dejan de verificar, también las ya instaladas (`Modulos/Core/Core.Aplicacion/Licencias/LicenciasGuardadas.cs:33-52`). La sucursal sigue vendiendo (§4, regla 1);
- la lista que lleva un archivo cuenta solo si ese archivo lo firmó una llave no anulada (`VerificadorDeLicencia.cs:115`);
- la licencia nueva debe llevar un **número mayor que cualquiera que la sucursal tenga**, incluidas las que haya podido falsificar el ladrón: el número se compara antes de guardar la lista nueva (`Modulos/Core/Core.Aplicacion/Licencias/InstalarLicencia.cs:139-140`; `VerificadorDeLicencia.cs:141`). Qué número usar: P6;
- la sucursal deduce las anuladas de los archivos que tiene guardados (`LicenciasGuardadas.cs:33-52`): al restaurar un respaldo anterior al robo se vuelve a cargar la licencia más reciente.

**Hueco conocido:** `licencias emitir` en IT-1142 no tiene parámetro para incluir la lista de anuladas, aunque el firmador de IT-1141 la admite. Sin eso, antes del portal el paso 5 no se puede hacer (P7).

## 7. Pérdida o robo de una raíz (SPEC §10, fila 3)

**Pérdida de la principal** (nadie más la tiene):

1. Comprobar primero la otra copia (§2).
2. Si no existe, firmar las llaves de emisión y las anuladas con la **reserva**. Las sucursales ya la aceptan, sin cambios.
3. Planear el reemplazo: ceremonia nueva (§3) y entrega de las dos públicas nuevas a centrales y sucursales en una versión nueva (§10). La pública retirada se quita cuando ya ninguna licencia instalada dependa de una cadena firmada con ella.

**Robo de una raíz:** quien la tenga puede firmar llaves de emisión y listas de anuladas que las sucursales aceptan. **No hay anulación de una raíz** en el formato: el único remedio es quitar su pública de `RaicesPublicas` en cada central y sucursal, poner las nuevas y volver a emitir las licencias con una cadena firmada por una raíz vigente. Mientras una sucursal conserve la pública robada, sigue expuesta.

La especificación dice que «la aplicación trae» las dos públicas (§6); el código las toma de configuración (`OpcionesDeLicencia.cs:15`) y el repositorio no define quién la pone. El mecanismo de reemplazo queda pendiente (P5).

Si se pierden las dos raíces no se pueden firmar llaves de emisión nuevas: se sigue hasta que venza la vigente y se reemplazan las públicas como arriba.

## 8. Prueba en seco, antes de la primera venta (SPEC §10, fila 3)

Obligatoria, con **llaves desechables**, una organización de prueba y una sucursal de prueba que después se borra. Ninguna pública desechable queda en una instalación real.

| # | Paso | Resultado esperado |
|---|---|---|
| 1 | §3 y §4 completos | Privadas cifradas; solo se imprimen públicas |
| 2 | `licencias emitir --emision ARCH --cadena ARCH --solicitud ARCH.json --salida ARCH` e `instalar-licencia <archivo>` (`Anfitrion.Sucursal/Program.cs:25-31`) | Instalada |
| 3 | Cambiar un carácter del documento e instalar | 422 `core.licencia.no_valida` |
| 4 | Rotar por robo (§6) | La nueva se instala; la anterior vuelve a intentarse y se rechaza |
| 5 | Firmar una llave de emisión con la **reserva**, emitir e instalar | Instalada, sin cambiar la configuración |
| 6 | Reemplazar las públicas de la sucursal de prueba (§7) | Acepta las nuevas y rechaza las retiradas |
| 7 | Leer las privadas desde la segunda copia | Se abren con su frase |

**Acta** (se guarda fuera del repositorio; dónde: P2): fecha; participantes y papel; commit de la herramienta; equipo usado; huellas de las públicas; `llaveId`, `desde` y `hasta`; resultado de los 7 pasos; destrucción de las llaves desechables; firmas del custodio y del testigo. La ceremonia real usa el mismo formato, sin los pasos de prueba.

## 9. Lo que nunca se hace (SPEC §11; regla dura de secretos)

- [ ] Copiar una raíz, o su frase, a un servidor, incluido el central.
- [ ] Generar o usar una raíz en un equipo con red.
- [ ] Pegar llaves o frases en chats, correos, tickets, pull requests o asistentes de IA.
- [ ] Subir privadas al repositorio (es público) o a la integración continua, ni como secreto.
- [ ] Guardar la llave de emisión o su frase en la base o en un `appsettings` del repositorio.
- [ ] Guardar una privada sin cifrar, o la frase junto a la llave.
- [ ] Usar llaves de prueba en producción, o las reales en una prueba.
- [ ] Reutilizar un `llaveId`.
- [ ] Meter datos personales o precios en una licencia (§6).

## 10. Preguntas pendientes (no se deciden aquí)

| # | Pregunta | Para |
|---|---|---|
| P1 | N7: quién guarda la raíz y la reserva y dónde está la segunda copia. DEC-140 registra una respuesta sobre quién y cuántas copias: ¿cierra N7, y vale también para la reserva? Los lugares no están registrados | Ortega |
| P2 | Quién es testigo y quién opera el central; dónde se guardan las actas | Ortega |
| P3 | Dónde y cómo se guardan las frases, y quién puede abrirlas si falta el custodio | Ortega |
| P4 | Vigencia de la llave de emisión y cada cuánto se rota | Ortega |
| P5 | Cómo llegan las raíces públicas a cada instalación y cómo se reemplazan (instalador, versión nueva) | Coordinador (SPEC-INS-002) |
| P6 | Regla para el número de la licencia al recuperarse de un robo | Coordinador |
| P7 | Agregar a `licencias emitir` la lista de anuladas antes de construir IT-1142 | Coordinador |
