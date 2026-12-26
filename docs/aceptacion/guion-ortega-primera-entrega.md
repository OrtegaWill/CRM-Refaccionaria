# Guion de aceptación para Ortega: primera entrega

> **BORRADOR. No usar todavía.** Este documento queda en borrador hasta que se cumplan las puertas de DEC-323 (comprobadas con `docs/herramientas/puertas-instalador.sh`, IT-930): PR 716 y PR 669 fusionados; IT-852 parte B fusionada; IT-873 sin discrepancias abiertas; PR único `integra/autorizacion-fase1` a `main` con Linux y Windows en verde; flujo `instalador` corrido a mano; CI y escaneo de secretos en verde. Cuando se cumplan, el coordinador quita este encabezado y avisa por duet.

- **Para:** Ortega. **Ficha:** IT-933. **Fecha de redacción:** 2026-12-26.
- **Qué es esta entrega:** el instalador de pruebas con la autorización de equipos (fase 1) y el rediseño de pantallas en PC (DEC-319, DEC-323).
- **Datos:** todos ficticios. Donde ves `<servidor>:<puerto>` o `<código>`, es lo que muestra el instalador o la pantalla. No escribas datos reales en ningún campo de prueba.
- **Este documento no repite pasos.** Cada paso remite al guion o guía que lo detalla. Si una remisión dice **[PENDIENTE DE FUSIÓN]**, ese paso no se puede hacer hasta que ese PR esté en `main`.

## Palabras que verás
- **Suma SHA-256:** huella de control del paquete; sirve para saber que no se alteró al bajarlo.
- **TPM:** chip de seguridad de la PC. Algunos pasos lo piden.
- **Dominio:** la red de la empresa, con sus reglas de Windows. Algunos pasos lo piden.
- **Certificado:** archivo que identifica a la PC o al servidor.
- **Duet:** canal donde el coordinador te avisa.
- **PR:** cambio de código propuesto y ya registrado; «fusionado» quiere decir que ya está en la versión principal.

## Cómo marcar cada paso
- **PASA:** lo que ves coincide con «Debes ver».
- **FALLA:** no coincide. Anota la pantalla, el menú, lo que viste (puedes tomar captura) y el paso. **No lo repitas tres veces:** anótalo y avísame.
- **No probado:** no tenías el equipo o el permiso (por ejemplo, PC sin TPM o sin administrador). No cuenta como PASA.

## A. Antes de empezar
Sigue la sección A de `docs/guias/lista-verificacion-post-instalacion.md`: paquete, suma SHA-256, PC y navegador. Si la suma no coincide, **no instales** y avísame.

## B. Instalar y confirmar
1. Instala la sucursal con el instalador de la primera entrega. Sigue la sección B de la lista de verificación.
   - Debes ver: el instalador termina sin error y te da el servidor y el puerto.
2. Confirma con las pruebas de humo posteriores a la instalación (IT-931): **[PENDIENTE DE FUSIÓN]**. Mientras no exista, marca este paso como «no probado» y sigue con C.
   - Debes ver: la lista de humo sale toda en PASA.

## C. Autorizar la primera PC
1. En la PC, haz lo que describe la sección 1 de `docs/aceptacion/guion-autorizacion-fase1.md` (autorizar una PC). Ese guion ya dice qué requiere administrador, TPM o dominio.
   - Debes ver: aparece un código de 8 dígitos (`<código>`).
   - Remite: IT-849 (PR 711, fusionado) y el guion de autorización.
2. Activa la PC con el código y entra, como indica la sección 2 del mismo guion.
   - Debes ver: la PC entra y no pide autorizarse otra vez.
3. Entra a **Administración** (pantalla de equipos; sección 7 del guion de autorización).
   - Debes ver: la PC aparece con el estado **«Activa»**.

## D. Revocar y autorizar de nuevo
1. Revoca la PC (sección 6 del guion de autorización).
   - Debes ver: el estado cambia a revocada, y la PC no entra. Si entra, es FALLA.
2. Autoriza otra vez la misma PC (sección 5 del guion de autorización).
   - Debes ver: la PC vuelve a quedar **«Activa»** con el mismo identificador de equipo que tenía.

## E. Una venta de punta a punta
1. Con el usuario cajero, haz una venta con una sola línea y un cobro completo, siguiendo los pasos 4 y 5 de `docs/aceptacion/guion-prueba-a-fondo-rediseno.md`.
   - Debes ver: el ticket y el total cuadran con lo cobrado.
2. Revisa en el menú Ventas que esa venta aparece **una sola vez**, con **un solo folio**.
   - Debes ver: un folio, sin duplicados. Si aparecen dos, es FALLA.

## F. Cinco pantallas del rediseño (PC, tema claro y oscuro)
Para cada pantalla, mira en claro y luego en oscuro. Los pasos completos están en el guion de rediseño; aquí solo lo que debes ver.

| # | Pantalla | Debes ver (resumen) | Remite a |
|---|---|---|---|
| 1 | Encabezado (en cualquier pantalla) | Logo, nombre del negocio, avisos, usuario, tema, bloquear y salir; el encabezado queda fijo al bajar | Sección 2 del guion de rediseño |
| 2 | Venta | Los 20 más vendidos al abrir; flechas y doble clic funcionan; Enter con la búsqueda vacía no agrega nada | Sección 4 del guion de rediseño |
| 3 | Seguimiento > Por seguir | «Todos» junta cotizaciones y presupuestos, con la columna «Documento» | Sección 5 del guion de rediseño |
| 4 | Caja > Turno actual | Cuatro indicadores con sus notas: cobros, pendientes, entradas y salidas | Sección 6 del guion de rediseño (PR 727, fusionado) |
| 5 | Administración | Pestañas y tablas con el mismo aspecto que el resto; la lista de equipos cuadra con la sección C | Sección 3 del guion de rediseño y sección 7 del guion de autorización |

Para cada pantalla también comprueba: títulos y cifras sin cortar con «…»; tablas con encabezado fijo y 50 filas por página; texto legible en tema oscuro (sección 10 del guion de rediseño).

## G. Qué NO está en esta entrega
Esto no lo pruebas ni lo esperas en esta entrega (DEC-319):
- Celulares y tabletas (fase 2: IT-854 a IT-856).
- Fase 3 (IT-858 a IT-860).
- Mac como puesto de trabajo: IT-861 queda para la segunda entrega. Aunque DEC-316 la incluye en la autorización, esta entrega no trae su guion.
- Eventos con filas en lotes (IT-876).
- Restauración de respaldos R6 a R8.
- Timbrado fiscal productivo. Solo modo demo (DEC-295, DEC-310).
- Android: si lo intentas, no se toma como prueba. Las pruebas de Android de la fase 0 están **«Aceptada sin ejecutar»** (DEC-322), no «Pasa».

## H. Tabla final y firma
| Sección | Pasos | PASA | FALLA | No probado |
|---|---|---|---|---|
| A. Antes de empezar | | | | |
| B. Instalar y confirmar | 2 | | | |
| C. Autorizar la primera PC | 3 | | | |
| D. Revocar y autorizar de nuevo | 2 | | | |
| E. Una venta | 2 | | | |
| F. Cinco pantallas | 5 | | | |

- Fallas (sección y paso, con captura o descripción): ______________________
- Resultado general: ☐ Aceptada  ☐ Aceptada con pendientes  ☐ No aceptada

Firma de Ortega: ______________________ Fecha: __________

> La aceptación es humana. Ningún agente firma por el cliente ni activa pagos.
