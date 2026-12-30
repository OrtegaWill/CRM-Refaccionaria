# ADR-015: Modo emergencia contra el central cuando cae el servidor de la sucursal

- **Estado**: Aceptado (Ortega, DEC-243) el 2026-12-06; **enmendado por SC-037** (Ortega, DEC-352, 2026-12-30: punto 6, emergencia por huella), con DV2-01 = A, DV2-06 = B y las demás dudas de su parte (DV2-02 a DV2-09) resueltas por su recomendación escrita; los valores del negocio quedan «pendiente de dato». Aplicado por SC-035. Programar sigue requiriendo el plan técnico aprobado de cada iteración (DEC-032)
- **Fecha**: 2026-12-06
- **Origen**: DEC-243 (aceptación); DEC-093 y SC-009 §2 (se reabre DEC-038); DEC-085 (token del central, 10 horas); DEC-086 (acceso remoto con segundo factor); ADR-012 (lo sustituye en la parte del modo emergencia); ADR-016 (clave pública de la PC replicable); SPEC-SYN-002 §9.4 (época de emergencia); C-05, R-11; FR-SYN-013, FR-SYN-014, BR-SYN-005, BR-SYN-006, BR-CORE-006, BR-INV-006
- **Dudas de negocio**: `docs/propuestas/v2/dudas-negocio.md` (DV2-nn). Resueltas: DV2-01 = A (solo servidor caído con internet), DV2-02 = A, DV2-03 = A, DV2-05 = A, DV2-06 = B (credencial de emergencia propia), DV2-07 = B, DV2-09 = A. **Pendiente de dato:** DV2-04 (minutos sin latido), prefijo de la serie de DV2-05, DV2-08 (plazo para pedir factura)

Sustituye en ADR-012 solo esta frase: «el modo emergencia queda fuera del producto comprometido». Lo demás de ADR-012 se mantiene (la terminal no guarda datos de negocio; continuidad por respaldo y restauración).

## Contexto

| Hecho | Fuente |
|---|---|
| El dueño del producto decidió que el modo emergencia entra al producto: con el servidor de la sucursal caído, las PCs operan contra el central por internet, con tokens del central y acceso de 10 horas | DEC-093, DEC-085 |
| ADR-012 lo rechazó por crear dos fuentes de verdad para existencia y folios | ADR-012; `arquitectura-local-first.md` §2 (nivel 3) |
| El riesgo crítico: el central escribe mientras la sucursal tiene operaciones sin enviar → folios duplicados, existencia irreal, doble timbrado | R-11, C-05 |
| SC-009 exige que el ADR resuelva: operaciones permitidas, folios, existencia y conciliación; además entrega y acceso remoto | SC-009 §2 |
| El central (V1-a) ya tendrá: identificadores globales, eventos completos, época por sucursal, clave pública de las PCs, usuarios con estado y roles | SPEC-SYN-002 §5, §8.9, §9.4; ADR-016 |
| La contraseña de mostrador **no sale de la sucursal** (4 a 8 caracteres) | SPEC-SYN-002 §10; DEC-085 |
| Certificados fiscales y credenciales del proveedor de timbrado **no suben** al central | SPEC-SYN-002 §10 |
| La terminal hoy no tiene trabajador de servicio (service worker): sin servidor de la sucursal la aplicación no abre | Revisión de `src/frontend` el 2026-12-06 |
| La clave privada de la PC está en IndexedDB y pertenece al **origen** de la sucursal; una página servida desde el central no puede usarla | ADR-016 punto 1; regla de mismo origen del navegador |
| El roadmap pone en V2 «operación sin servidor de sucursal» (nivel 2: la terminal vende sola con folio provisional, FR-SYN-013); es otro mecanismo para la misma falla | Roadmap §3 etapa 8; `arquitectura-local-first.md` §6 |

## Decisión

1. **Un solo escritor a la vez.** Para cada sucursal, en todo momento opera su servidor **o** el central en emergencia, nunca los dos. El central guarda el estado por sucursal: `normal`, `emergencia`, `conciliando`. Mientras no esté en `normal`, el servidor de la sucursal que vuelva no confirma operaciones nuevas (responde 409 `syn.emergencia.activa`) hasta terminar la conciliación (punto 9).
2. **Activación manual y con prueba de caída.** El modo lo abre una persona con permiso `syn.emergencia.activar` (en la semilla, el Gerente de la sucursal, con alcance de su sucursal; DV2-09 = A) desde el portal central, con segundo factor (DEC-086, DEC-140). El central solo lo permite si la sucursal no ha llamado en `syn.emergencia.minutos_sin_latido` (valor del negocio, **pendiente de dato**, DV2-04: sin valor capturado la emergencia no se puede abrir). Al abrirlo, el central deja una **orden** `suspenderVenta` que la sucursal ejecuta en su siguiente llamada (la sucursal siempre llama, SPEC-SYN-002 §4.1). Queda en bitácora del central.
3. **Época de emergencia.** Abrir el modo abre una época de emergencia de la sucursal (SPEC-SYN-002 §9.4). Todo documento creado en emergencia lleva esa época, la sucursal de la sesión y un identificador global (ADR-004).
4. **Operaciones permitidas (lista cerrada; DV2-03).**

   | Se permite | No se permite |
   |---|---|
   | Venta de contado con cobro en efectivo o con referencia de terminal bancaria | Crédito, abonos, anticipos, saldo a favor |
   | Consulta de catálogo, precio vigente (versión publicada) y última existencia conocida con su antigüedad | Cancelación, devolución, cotización, compras, recepciones, traspasos, ajustes, conteos |
   | Apertura y corte de un **turno de emergencia** por caja | Factura y timbrado (se piden después, punto 8) |
   | Reimpresión del comprobante de la venta de emergencia | Taller, administración, cambios de catálogo o precios |

   Descuentos: las mismas reglas de VEN (uno por línea, el mayor, nunca se suman; BR-VEN-004). Lo que exija autorización solo se concede si el autorizador entra en emergencia con su credencial (punto 6); si no, la línea no se vende.
5. **Folios.** El central asigna folios de una **serie de emergencia** propia de la sucursal y del tipo de documento, con prefijo distinto del normal (DV2-05 = A; el prefijo lo elige el negocio, **pendiente de dato**). Es consecutiva y sin huecos dentro de su serie (BR-CORE-006); nunca choca con la serie normal. El folio de emergencia es **definitivo**: al conciliar no se renumera (a diferencia del folio provisional del nivel 2, BR-SYN-006).
6. **Identidad en emergencia.**
   - **PC:** la misma de ADR-016 y ADR-018. La aplicación sigue en el origen de la sucursal, servida desde la caché de un trabajador de servicio, y llama a la API del central (CORS limitado a los orígenes registrados de cada sucursal). El central reconoce la PC por una de dos vías, según el método con que fue autorizada: (a) **equipo con huella (ADR-018):** la huella SHA-256 del certificado de cliente de la conexión, que el central recibe solo de su proxy de confianza (Caddy) en un encabezado que Caddy sobrescribe siempre, y que debe coincidir con la huella replicada de una PC en estado `Activa` de esa sucursal; no hay desafío ni firma. La comprobación se hace **en cada petición** de emergencia, no solo al abrir la sesión: el token de 10 horas atado a la PC no la sustituye; el central compara la huella del encabezado con la huella de la PC del token y verifica que esa PC siga `Activa` (no suspendida ni revocada) en ese momento (ADR-018 decisión 5); (b) **equipo del método anterior:** la firma del desafío con la clave pública replicada (ADR-016), mientras dure la convivencia. Una PC suspendida o revocada no opera por ninguna de las dos vías (ADR-016 punto 3). La identidad de la PC (huella o clave) es un factor distinto de la identidad del usuario: no la sustituye ni la reemplaza (punto 6, segunda viñeta, sin cambio).
   - **Usuario:** la contraseña de mostrador no se usa ni sube. Entra con una **credencial de emergencia propia**, dada de alta antes en el central, más la PC autorizada como factor de posesión (DV2-06 = B; Ortega la acepta como protección equivalente a la de DEC-086), y solo si tiene el permiso `syn.emergencia.operar` en esa sucursal. El token lo emite el central, dura 10 horas y queda atado a la PC (DEC-085).
7. **Existencia.** El central no mueve el libro de inventario de la sucursal. Muestra la última existencia aplicada, con su fecha. Vender un producto sin existencia conocida suficiente exige el parámetro de sucursal `inv.emergencia.vender_sin_existencia` encendido (BR-INV-006; DV2-07 = B, apagado por omisión); cada línea así queda marcada. Las salidas se registran **en la sucursal** al conciliar, como movimientos nuevos (BR-INV-001); si dejan saldo negativo, van a `inv_negativo_pendiente` para regularizar (FR-INV-014).
8. **Fiscal.** En emergencia no se timbra (las credenciales no están en el central). La venta de emergencia se factura después, en la sucursal, una sola vez (BR-FIS-002): por solicitud del cliente o en la factura global (BR-FIS-001). El plazo para pedirla lo fija el negocio con el contador (DV2-08, **pendiente de dato**; recomendación: el mismo de una venta normal).
9. **Conciliación al volver la sucursal** (en este orden, con avance visible en el portal y en la sucursal):
   1. Una persona con `syn.emergencia.activar` pide cerrar; el central deja de aceptar ventas de emergencia y cierra los turnos de emergencia abiertos con su corte.
   2. La sucursal envía su bandeja de salida pendiente (lo que hizo antes de caer). Si arrancó desde un respaldo, se aplica primero el procedimiento de época de SPEC-SYN-002 §8.9.
   3. El central entrega a la sucursal los eventos de la época de emergencia. La sucursal los aplica con los aplicadores de cada módulo: crea los documentos con su folio de emergencia, sus pagos y sus turnos, y registra las salidas de inventario con la fecha real de la venta y la marca `emergencia`.
   4. Verificación: totales por día y por forma de pago, número de documentos y movimientos, contra el central (patrón de SPEC-SYN-002 §8.10). Una diferencia detiene el paso 5 y va a la cola de revisión.
   5. El central pone la sucursal en `normal` y la sucursal reabre la venta.
   Cada paso es idempotente: repetirlo no duplica (BR-SYN-004, ADR-011).
10. **Entrega.** Después de V1-a (sincronización probada en operación, DP-05) y como parte de V2. Su especificación es SPEC-SYN-005 (`08-specifications/administracion/SPEC-SYN-005-modo-emergencia.md`, Aprobada, DEC-243).
11. **Nivel 2 (la terminal vende sola).** No se construye con este ADR. Queda como alternativa futura si el negocio necesita vender sin red local ni internet (DV2-01 = A). Para la caída total sigue el procedimiento en papel con captura diferida (`arquitectura-local-first.md` §5).

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| No tener modo emergencia (ADR-012 tal cual) | Contra DEC-093 |
| Nivel 2: la terminal guarda catálogo, precios y un bloque de folios y vende sola | Duplica reglas de precio, descuento y existencia en el navegador; es una sucursal en miniatura con su propia sincronización (`arquitectura-local-first.md` §4). Más costoso (13 puntos solo la historia) y no cubre lo que DEC-093 pidió |
| Central en emergencia sin orden de suspender a la sucursal | Si el servidor solo perdió la red local con algunas PCs, venderían los dos: doble escritor (R-11) |
| Folio provisional del central y renumerar al conciliar | El cliente ya tiene un ticket impreso con un folio; renumerar crea dos folios para la misma venta |
| Central mueve el inventario de la sucursal | Rompe dueño único del dato (BR-SYN-005) y el libro de la sucursal |
| Subir la contraseña de mostrador al central | Contraseña de 4 a 8 caracteres adivinable si se roba la base central (SPEC-SYN-002 §10) |
| Página servida por el central con una segunda activación de cada PC | Viable (alternativa técnica T-02 de SPEC-SYN-005); obliga a activar cada PC dos veces y a mantener dos identidades |
| Timbrar desde el central | Exige subir certificados y credenciales fiscales al central, contra SPEC-SYN-002 §10 |

## Consecuencias

- **Nuevo en la terminal:** trabajador de servicio que guarda la aplicación y permite abrirla sin servidor de la sucursal; cambio de la dirección de la API al central en emergencia. Excepción: la terminal sigue sin guardar datos de negocio.
- **Nuevo en el central:** estado de emergencia por sucursal, series de emergencia, rutas de venta, cobro y turno en modo central, emisión de tokens con credencial central y CORS por sucursal.
- **Nuevo en la sucursal:** bloqueo de venta por orden del central; aplicadores de los eventos de emergencia (venta, cobro, turno, salida de inventario).
- **Riesgo que se acepta:** vender existencia que no hay (mitigado por el parámetro y la lista de negativos); ventas de emergencia sin factura hasta conciliar.
- **No cubre:** caída de internet y del servidor a la vez; caída de la red local que deja sin salida a internet; caída del central. Para eso, el papel.
- **Pruebas obligatorias:** doble escritor imposible (sucursal vuelve con emergencia abierta), conciliación repetida sin duplicar, restauración de respaldo más emergencia, folios sin choque, PC revocada en emergencia. Mutaciones en folios, inventario y dinero (DEC-110).
- **Documentos que cambian por esta aceptación:** README de ADR (hecho en SC-035). Quedan para una solicitud de cambio posterior del coordinador: `arquitectura-local-first.md` §2 (nivel 3), FR-SYN-014 (de FUT a V2), SPEC-SYN-001 (ajustes de SC-009 §3), SPEC-SYN-002 §9.4. ADR-012 no se edita (un ADR aceptado no se edita): esta sustitución parcial queda declarada aquí y en el índice.
