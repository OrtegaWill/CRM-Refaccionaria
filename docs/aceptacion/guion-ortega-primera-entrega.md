# Guion de aceptación para Ortega: primera entrega

> **BORRADOR. No usar todavía.** Este documento queda en borrador hasta que se cumplan las puertas de DEC-323 (comprobadas con `docs/herramientas/puertas-instalador.sh`, IT-930). Estado al 2026-12-27: PR 716 (IT-852 partes A y B) fusionado en `integra/autorizacion-fase1`; PR 669 fusionado en `main`. Faltan: IT-873 sin discrepancias abiertas; el PR único `integra/autorizacion-fase1` a `main` (PR 855, en borrador) con Linux y Windows en verde; flujo `instalador` corrido a mano; CI y escaneo de secretos en verde. Cuando se cumplan, el coordinador quita este encabezado y avisa por duet.

- **Para:** Ortega. **Ficha:** IT-933. **Fecha de redacción:** 2026-12-26; al día con `main` y con `integra/autorizacion-fase1` el 2026-12-27.
- **Qué es esta entrega:** el instalador de pruebas con la autorización de equipos (fase 1) y el rediseño de pantallas en **PC con Windows** (DEC-319, DEC-323). La Mac se prueba aparte, con las pruebas de la Fase 0 (sección G).
- **Datos:** todos ficticios. Donde ves `<servidor>:<puerto>`, `<código>` o `<huella>`, es lo que muestra el instalador o la pantalla. No escribas datos reales en ningún campo de prueba.
- **Este documento no repite pasos.** Cada paso remite al guion o guía que lo detalla. Si una remisión dice **[PENDIENTE DE FUSIÓN]**, ese paso no se puede hacer hasta que ese PR esté en `main`.
- **Dónde está cada cosa:** la autorización de PCs (Administración > PCs con «Autorizar de nuevo», el guion `autorizar-equipo.ps1` y la guía `docs/guias/autorizar-equipos.md`) está fusionada en la rama `integra/autorizacion-fase1` y llega a `main` con el PR 855 **[PENDIENTE DE FUSIÓN]**. El instalador de esta entrega sale de `main` después de esa fusión; por eso las secciones C y D solo se pueden hacer con ese instalador.

## Palabras que verás
- **Suma SHA-256:** huella de control del paquete; sirve para saber que no se alteró al bajarlo.
- **TPM:** chip de seguridad de la PC. Algunos pasos lo piden.
- **Dominio:** la red de la empresa, con sus reglas de Windows. Algunos pasos lo piden.
- **Certificado:** archivo que identifica a la PC o al servidor.
- **Autoridad local y su huella:** el certificado del servidor que cada PC debe aceptar, y la huella para comprobar que es el correcto. Las muestra el instalador.
- **PowerShell:** la ventana de comandos de Windows donde se corre el guion para autorizar la PC.
- **Duet:** canal donde el coordinador te avisa.
- **PR:** cambio de código propuesto y ya registrado; «fusionado» quiere decir que ya está en la versión principal (`main`) o en la rama que se indica.

## Cómo marcar cada paso
- **PASA:** lo que ves coincide con «Debes ver».
- **FALLA:** no coincide. Anota la pantalla, el menú, lo que viste (puedes tomar captura) y el paso. **No lo repitas tres veces:** anótalo y avísame.
- **No probado:** no tenías el equipo o el permiso (por ejemplo, PC sin TPM, sin administrador o sin una segunda PC). No cuenta como PASA.

## A. Antes de empezar
Sigue la sección A de `docs/guias/lista-verificacion-post-instalacion.md`: el paquete y su archivo `.sha256`, la suma, la carpeta y lo que debes tener a la mano. Si la suma no coincide, **no instales** y avísame.

## B. Instalar y confirmar
1. Instala la sucursal con el instalador de la primera entrega. Sigue la sección B de la lista de verificación.
   - Debes ver: código de salida 0, y el instalador te muestra **una sola vez** la contraseña temporal del administrador, el **código de activación de la primera PC** (8 dígitos, un solo uso, vence en 15 minutos) y la huella de la autoridad local. Anótalos en el momento.
   - Si el código venció antes de usarlo, se pide otro con `comando.ps1 codigo-primera-pc` (lo explica `refaccionarias-platform/instalador/LEEME.md`, en «Código de la primera PC»).
2. Confirma con las pruebas de humo posteriores a la instalación (IT-931, PR 786): **[PENDIENTE DE FUSIÓN]**. Mientras no esté en `main`, marca este paso como «no probado» y sigue con C.
   - Debes ver: la lista de humo sale toda en PASA.

## C. Autorizar la primera PC
1. En la PC, haz que confíe en el servidor: en PowerShell **como administrador**, `confiar-pc.ps1` con la autoridad y su huella, y la preparación de Edge y Chrome (pasos 0.1 y 0.2 de `docs/aceptacion/guion-autorizacion-fase1.md`). También puede hacerlo el guion del paso C.2 si le das `-Autoridad` y `-Huella` (sección 2 de `docs/guias/autorizar-equipos.md`).
   - Debes ver: «Listo: esta PC confía en la autoridad local de la sucursal.» y, al preparar, «… 2 entrada(s) agregada(s).»
   - Remite: IT-849 (PR 711, fusionado en `integra/autorizacion-fase1`).
2. En PowerShell **normal** (no «Ejecutar como administrador»), con la cuenta de Windows de siempre, corre `autorizar-equipo.ps1` con la dirección y el código de la primera PC (paso 1.2 del guion de autorización; sección 2 de la guía).
   - Debes ver: Windows pide un solo permiso de administrador; al aprobarlo, «Equipo autorizado (protección: tpm).» o «… (protección: software).» Anota cuál salió.
   - Si sale otro mensaje, la tabla «Mensajes y códigos de salida» de la guía dice qué significa.
3. Cierra **todas** las ventanas de Edge y Chrome, abre `https://<servidor>:<puerto>` y entra con el administrador (sección 2 del guion de autorización).
   - Debes ver: entra sin pedirte elegir certificado y sin aviso de seguridad; aparece el inicio de sesión. Al cerrar y abrir el navegador no pide autorizarse otra vez.
   - Remite: IT-843 (PR 709) e IT-850 (PR 715), fusionados en `integra/autorizacion-fase1`.
4. Entra a **Administración > PCs** (sección 7 del guion de autorización).
   - Debes ver: la PC con «(esta PC)» junto a su nombre, Estado **«Activa»**, Método «Equipo» y Protección «TPM» o «Software» (la misma que en C.2).
   - Remite: IT-851 (PR 717, fusionado en `integra/autorizacion-fase1`).

## D. Revocar y autorizar de nuevo (necesita una segunda PC con Windows)
Una PC no se puede revocar a sí misma (en su propia fila no aparece «Revocar»), así que esta sección usa una segunda PC. Si no tienes otra, marca D como «no probado».
1. En la primera PC, en Administración > PCs, pulsa **«Registrar PC»**, dale nombre y tipo, y luego **«Generar código»** en su fila. En la segunda PC repite C.1 a C.3 con ese código.
   - Debes ver: al generar, el aviso «Anótalo ahora» con el código y «Vence el …»; después, la segunda PC queda **«Activa»** en la lista.
2. Desde la primera PC, pulsa **«Revocar»** en la fila de la segunda y confirma (sección 6 del guion de autorización).
   - Debes ver: la fila queda en Estado **«Revocada»**. En la segunda PC, al volver a abrir la aplicación, «Este equipo no puede entrar» con el aviso «Se retiró la autorización de este equipo. Para usarlo otra vez, pide un código nuevo.» Si entra, es FALLA.
   - Remite: IT-846 (PR 737, fusionado en `integra/autorizacion-fase1`).
3. En la fila de la segunda PC pulsa **«Autorizar de nuevo»**, confirma con «Generar código» y, en la segunda PC, corre otra vez `autorizar-equipo.ps1` con ese código (pasos 5.2 y 6.4 del guion de autorización; sección 4 de la guía).
   - Debes ver: es **la misma fila** (no aparece una PC nueva): vuelve a **«Activa»** con el mismo nombre y tipo, y su **«Historial»** conserva lo anterior. La segunda PC vuelve a entrar.
   - Remite: IT-845 (PR 730) e IT-851 (PR 717), fusionados en `integra/autorizacion-fase1`.

## E. Una venta de punta a punta
1. Con el usuario cajero, en **Venta**, haz una venta con una sola línea y cóbrala completa, siguiendo los pasos 4 y 5 de la sección 4 de `docs/aceptacion/guion-prueba-a-fondo-rediseno.md`.
   - Debes ver: el ticket y el total cuadran con lo cobrado.
2. Revisa en **Ventas > Documentos** que esa venta aparece **una sola vez**, con **un solo folio** (columna «Folio»).
   - Debes ver: un folio, sin duplicados. Si aparecen dos, es FALLA.

## F. Cinco pantallas del rediseño (PC, tema claro y oscuro)
Para cada pantalla, mira en claro y luego en oscuro. La referencia detallada es `docs/aceptacion/guion-prueba-a-fondo-rediseno.md` (IT-899); aquí solo lo que debes ver.

| # | Pantalla | Debes ver (resumen) | Remite a |
|---|---|---|---|
| 1 | Encabezado (en cualquier pantalla) | Logo, nombre del negocio, «Comandos» con Ctrl K, avisos, usuario, tema, bloquear y cerrar sesión; como máximo cinco estatus a la vista y el resto en «Más (n)»; el encabezado queda fijo al bajar | Sección 2 del guion de rediseño |
| 2 | Venta | Al abrir, «Los más vendidos de los últimos 90 días» (20 artículos); flechas y doble clic funcionan; Enter con la búsqueda vacía no agrega nada | Sección 4 del guion de rediseño |
| 3 | Seguimiento > Por seguir | En «Documento», la opción «Todos» junta cotizaciones y presupuestos, con la columna «Documento» | Sección 5 del guion de rediseño |
| 4 | Caja > Mi turno | Cuatro indicadores: «Cobros del turno», «Pendientes de cobro que dejaste», «Entradas» y «Salidas y retiros» (estos dos con su nota de movimientos). El guion de rediseño la llama «Turno actual» | Sección 6 del guion de rediseño (IT-881, PR 727, fusionado) |
| 5 | Administración | Pestañas y tablas con el mismo aspecto que el resto; la lista de Administración > PCs cuadra con las secciones C y D | Sección 3 del guion de rediseño y sección 7 del guion de autorización |

Para cada pantalla también comprueba: títulos y cifras sin cortar con «…»; tablas con encabezado fijo y 50 filas por página; texto legible en tema oscuro (secciones 3 y 10 del guion de rediseño).

Nota: **Administración > Exportaciones** (IT-892, PR 758) ya está en `main`. Solo muestra la lista de exportaciones de toda la empresa, sin descargar («Solo se ven: el archivo lo descarga quien lo pidió»). Tiene su propio permiso, que de inicio solo tiene el administrador; un usuario sin ese permiso no ve la pestaña. No es una de las cinco pantallas; si la revisas, anótalo aparte.

## G. Qué NO está en esta entrega
Esto no lo pruebas ni lo esperas en esta entrega (DEC-319, DEC-323):
- Celulares y tabletas (fase 2: IT-854 a IT-856).
- Fase 3 (IT-858 a IT-860).
- **Mac:** esta entrega no trae guion ni instalador para autorizar una Mac (IT-861; sus PR 765 y 768 siguen en borrador). La Mac se prueba con las pruebas de la Fase 0 (`docs/herramientas/fase0-equipo/GUIA.md`, sección M), junto con las de Windows (DEC-330 punto 10, DEC-331 punto 15). Lo que salga se anota en esas pruebas, no en la tabla H.
- Eventos con filas en lotes (IT-876).
- Restauración de respaldos R6 a R8.
- Timbrado fiscal productivo. Solo modo demo (DEC-295, DEC-310).
- Android: si lo intentas, no se toma como prueba. Las pruebas de Android de la fase 0 están **«Aceptada sin ejecutar»** (DEC-322), no «Pasa».

## H. Tabla final y firma
| Sección | Pasos | PASA | FALLA | No probado |
|---|---|---|---|---|
| A. Antes de empezar | 1 | | | |
| B. Instalar y confirmar | 2 | | | |
| C. Autorizar la primera PC | 4 | | | |
| D. Revocar y autorizar de nuevo | 3 | | | |
| E. Una venta | 2 | | | |
| F. Cinco pantallas | 5 | | | |

- Fallas (sección y paso, con captura o descripción): ______________________
- Resultado general: ☐ Aceptada  ☐ Aceptada con pendientes  ☐ No aceptada

Firma de Ortega: ______________________ Fecha: __________

> La aceptación es humana. Ningún agente firma por el cliente ni activa pagos.
