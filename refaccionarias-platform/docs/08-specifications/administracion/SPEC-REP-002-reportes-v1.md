# SPEC-REP-002 — Reportes de V1: compras, por pagar, antigüedad, indicadores de taller y CRM, traspasos y consolidado

| | |
|---|---|
| Módulo | REP |
| Entrega | V1 |
| Estado | **Aprobada (DEC-239)** el 2026-12-06 por el dueño del producto, con las recomendaciones de las dudas DN-R-01 a DN-R-10 (§12). Lo marcado «pendiente de dato» lo fija el negocio y no se inventa |
| Depende de | SPEC-REP-001 (reglas comunes, exportación, contratos en proceso; no se repiten), SPEC-COM-002 y SPEC-FIN-002 (borradores V1-b, aún sin aprobar: el §5.1 no se programa antes), SPEC-FIN-001, SPEC-TAL-001 a 005, SPEC-CRM-001, SPEC-INV-003 (traspasos), SPEC-SYN-002 y SPEC-SYN-003 (consolidado) |
| Decisiones | ADR-005 (REP solo lee consultas publicadas), BR-REP-001, DEC-160 (fecha de venta y de devolución), DEC-209 (CRM y avisos en V1) |

## 1. Objetivo

Completar los reportes que SPEC-REP-001 dejó para V1, con cifras que coinciden con los documentos que las originan y, en el consolidado, con la antigüedad del dato de cada sucursal.

## 2. Alcance

Incluye (FR-REP-004 resto, 007 resto, 008, 009, 011):

| Grupo | Reportes |
|---|---|
| Compras | Compras por proveedor; pendientes de recibir; requisiciones y órdenes abiertas |
| Pagar y cobrar | Por pagar y su antigüedad; antigüedad de cartera por cobrar (FR-FIN-005) |
| Inventario V1 | Traspasos en tránsito y diferencias de traspaso; existencia en red (consulta, no reporte de periodo) |
| Taller V1 | Indicadores 3 a 9 y 11 de `06-modules/taller/README.md` §8 (el 1, 2, 10 y 12 ya están en SPEC-REP-001) |
| CRM | Actividades por vencer, oportunidades por etapa, clientes sin compra en un periodo (la conversión y las tareas vencidas ya están) |
| Consolidado | Los reportes de SPEC-REP-001 §5 con `alcance=empresa` desde el central, más comparativo entre sucursales |
| Tablero ejecutivo | Indicadores principales de la empresa (FR-REP-011), sobre lo anterior |

No incluye: analítica avanzada (FR-REP-010, futuro); pantallas del portal central, su acceso y sus tableros «Hoy», «Alertas» y «Estado» (SPEC-SYN-003 §7.2; este documento solo da las fórmulas y el contrato); reportes por lote o serie, por flotilla y precios por sucursal (V2); costos de mano de obra por técnico (README del taller, indicador 9); correo o envío programado de reportes (DN-R-09); cambios a los reportes de E1.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-REP-004 (resto), FR-REP-007 (resto), FR-REP-008, FR-REP-009, FR-REP-011; FR-FIN-005 (antigüedad) |
| Reglas | BR-REP-001; BR-COM-001 a 005 y BR-FIN-004 (lo que se mide); BR-INV-007 (tránsito) |
| Historias | US-REP-010 (consolidado y tablero), US-REP-005 (taller), US-CRM-012 (CRM). No define historias nuevas: US-REP-006 a 009 no existen |
| Casos de uso | UC-REP-01 |
| Criterios de aceptación | CP-REP-55 a 61 (§10) |

## 4. Entidades y modelo de datos

- **REP no agrega tablas de negocio.** Reutiliza `rep_exportacion` (SPEC-REP-001 §4).
- **Una sola excepción propuesta:** `rep_resumen_diario` en el central, que SPEC-SYN-003 §7.2 ya nombra para el comparativo. Columnas mínimas: `empresa_id`, `sucursal_id`, `dia`, `metrica` (clave de un catálogo cerrado), `valor`, `calculado_en`, `aplicado_hasta`. Única `(empresa_id, sucursal_id, dia, metrica)`. Se recalcula el día afectado cuando llega un evento atrasado; nunca es la fuente de un detalle (duda T1).
- Cada módulo publica sus consultas nuevas en su `ConsultasParaReportes.cs`, como en SPEC-REP-001 §6.1 punto 5.

## 5. Definición de los reportes

Las fórmulas son las del expediente; las que el README del taller marca como propuestas las valida el negocio antes de la aceptación. Importes sin impuesto salvo que se diga. Periodo, sucursal, paginación y alcance, como SPEC-REP-001 §6.1 punto 1.

### 5.1 Compras y por pagar (fuente COM y FIN; depende de V1-b)

| Reporte | Fórmula o contenido | Fuente | Permiso |
|---|---|---|---|
| Compras por proveedor | Suma del costo de recepciones confirmadas en el periodo, menos devoluciones a proveedor del periodo; desglose por proveedor, producto, marca, almacén | COM | `rep.compras.consultar` (nuevo) y `cat.costo.consultar` |
| Pendientes de recibir | Por línea de orden enviada: cantidad ordenada − cantidad recibida, con fecha esperada y días de atraso (hoy − fecha esperada, si es positivo); «al momento» | COM | `rep.compras.consultar` |
| Requisiciones y órdenes abiertas | Requisiciones `registrada` o `enAtencion`; órdenes `borrador`, `autorizada` o `enviada`, con antigüedad | COM | `rep.compras.consultar` |
| Por pagar | Saldo por proveedor: documentos abiertos, vencido y por vencer, saldo a favor aparte | FIN | `rep.pagar.consultar` (nuevo) |
| Antigüedad por pagar y por cobrar | Saldo por proveedor o cliente en rangos de días de vencido, según `vence`; «al momento» o a una fecha de corte | FIN | `rep.pagar.consultar`, `rep.caja.consultar` |

Los rangos de antigüedad son **pendiente de dato** (DN-R-02); sin rangos configurados, el reporte responde 422 `rep.antiguedad.sin_rangos` y no inventa ninguno. Solo se aceptan rangos contiguos (DEC-256 (5), IT-483): cada uno empieza en el fin del anterior más uno, el primero en 1 o más y solo el último puede ser abierto; con huecos o traslapes la respuesta es el mismo 422.

### 5.2 Inventario V1 (fuente INV; depende de SPEC-INV-003)

| Reporte | Fórmula o contenido | Fuente | Permiso |
|---|---|---|---|
| Traspasos entre sucursales | Por traspaso: folio, origen, destino, estado, enviado, recibido, dañado, diferencia, días en tránsito (hoy − enviado, si no está cerrado) | INV | `rep.inventario.consultar` |
| En tránsito | Σ `en_transito` por producto y sucursal destino, al momento | INV | `rep.inventario.consultar` |
| Diferencias de traspaso | Faltantes y daños del periodo por traspaso, producto y sucursal, con su ajuste y su estado | INV | `rep.inventario.consultar`; costo con `cat.costo.consultar` |
| Existencia en red | La consulta de SPEC-INV-003 §5.3, sin costos, con la fecha de cada sucursal | INV | `inv.existencia.consultar` |

### 5.3 Indicadores de taller V1 (fuente TAL; extiende `IConsultasTaller`)

Las fórmulas son las de `06-modules/taller/README.md` §8 y no se redefinen aquí; este documento fija solo el contrato.

| # | Indicador | Periodicidad | Observación para la construcción |
|---|---|---|---|
| 3, 4 | Tiempo de reparación; tiempo de espera | Semanal | «Horas hábiles» exige el calendario de la sucursal: sin él, el indicador responde 422 `rep.calendario.no_definido` (DN-R-04) |
| 5, 6 | Productividad por técnico; ocupación de bahías | Semanal | Mismo calendario; sin horas registradas el divisor es cero y devuelve `null`, no 0 |
| 7, 8 | Ingresos por mano de obra y por refacciones | Mensual | Salen de líneas de VEN con origen en orden (dato opaco para VEN), menos devoluciones por su propia fecha (DEC-160) |
| 9 | Rentabilidad por orden y mensual | Por orden y mensual | Sin costo de mano de obra hasta que existan reglas (DN-R-05); necesita `cat.costo.consultar` |
| 11 | Reingresos por garantía | Mensual | Cada orden cuenta una vez |

Permiso: `rep.taller.consultar`. Los indicadores 10 y 12 de E1/E2 no cambian.

### 5.4 Indicadores de CRM (fuente CRM; FR-CRM-014 resto)

| Indicador | Fórmula | Fuente |
|---|---|---|
| Oportunidades por etapa | Número e importe estimado por etapa, al momento | CRM |
| Clientes sin compra en N días | Clientes con compra anterior y ninguna en los últimos N días; N lo elige quien consulta (sin valor por omisión inventado, DN-R-06) | CRM, VEN por el contrato de seguimiento |
| Actividades por vencer | Abiertas con vencimiento en los próximos N días, por responsable | CRM |

CRM solo depende de TER (regla dura 3): la parte de compras la entrega el contrato `IDocumentosPorSeguir` ya existente; REP no obliga a CRM a leer VEN. Permiso: `rep.crm.consultar`, con los mismos roles que `crm.actividad.consultar_todas` (Administrador de empresa, Gerente de sucursal, Supervisor, Jefe de taller; Dirección en consulta), declarado en `permisos.md` §3.5 (SC-035, DEC-243 punto 3).

### 5.5 Consolidado y comparativo (FR-REP-009; BR-REP-001)

- Los mismos reportes de SPEC-REP-001 §5 y los de §5.1 y §5.2, con `alcance=empresa` ejecutado **en el central** sobre los eventos que las sucursales ya subieron. Una sola definición: el mismo periodo da el mismo número en la sucursal y en el central si el central está al día (SPEC-SYN-003 §7.2).
- **Toda respuesta consolidada trae `frescura: [ { sucursalId, aplicadoHasta, ultimaConexion, estado } ]`** y cada fila lleva su sucursal. Una sucursal sin datos recientes se lista aparte, con su hora; **nunca suma como cero** (BR-REP-001).
- Comparativo: venta neta, devoluciones, margen y descuento por sucursal y periodo, contra el periodo anterior de igual duración. Sin definir «mejor» ni metas (DN-R-07).
- Permiso: `rep.consolidado.consultar` (ya en `permisos.md`, Administrador de empresa y Dueño). Costos y márgenes solo con `cat.costo.consultar`.

### 5.6 Tablero ejecutivo (FR-REP-011)

Una página con tarjetas, cada una apuntando al reporte que la origina: venta neta del periodo, margen, cartera vencida, por pagar vencido, existencias por agotarse, sin movimiento, traspasos en tránsito, órdenes abiertas de taller, cumplimiento de fecha prometida. **Qué tarjetas ve cada rol y qué umbral las pone en alerta es pendiente de dato** (DN-R-08); sin umbral no hay color de alerta.

## 6. Contratos

### 6.1 API

Las rutas de SPEC-REP-001 §6 sin cambio (`GET /rep/{reporte}`, exportación, `GET /rep`). Claves nuevas del `reporte`: `compras-proveedor`, `pendientes-recibir`, `ordenes-abiertas`, `por-pagar`, `antiguedad`, `traspasos`, `en-transito`, `diferencias-traspaso`, `taller-{n}`, `crm-oportunidades`, `crm-sin-compra`, `crm-por-vencer`, `comparativo`, `tablero`.

| Regla | Respuesta |
|---|---|
| `alcance=empresa` sin `rep.consolidado.consultar` o sin asignación de empresa | 403 `rep.alcance.no_permitido` |
| Reporte de un módulo deshabilitado (COM, FIN, CRM, TAL) | No aparece en `GET /rep`; por ruta, 403 `core.modulo.deshabilitado` |
| Consolidado pedido en una sucursal sin central activo | 409 `rep.consolidado.sin_central` |
| Consolidado con una sucursal atrasada más allá del parámetro | 200, pero la sucursal sale en `frescura` con `estado: "atrasada"`; el total dice «no incluye a …» |
| Antigüedad sin rangos | 422 `rep.antiguedad.sin_rangos` |
| Indicador de taller sin calendario | 422 `rep.calendario.no_definido` |
| Cualquier filtro de otra empresa o sucursal no cubierta | 404 `core.no_existe` |

### 6.2 Contratos en proceso nuevos (solo lectura, mismo patrón que SPEC-REP-001 §6.1 punto 5)

| Interfaz | Métodos | Lo implementa |
|---|---|---|
| `Compras.Contratos.IConsultasCompras` | `ComprasPorProveedorAsync`, `PendientesDeRecibirAsync`, `OrdenesAbiertasAsync` | COM |
| `Finanzas.Contratos.IConsultasPorPagar` | `PorPagarAsync`, `AntiguedadAsync(alcance, corte, rangos, tipo: "pagar"\|"cobrar")` (amplía `IConsultasCartera`) | FIN |
| `Inventarios.Contratos.IConsultasInventario` | `TraspasosAsync`, `EnTransitoAsync`, `DiferenciasDeTraspasoAsync`, `ExistenciaEnRedAsync` | INV |
| `Taller.Contratos.IConsultasTaller` | Un método por indicador 3 a 9 y 11 | TAL |
| `Terceros.Contratos.IConsultasSeguimiento` | `OportunidadesPorEtapaAsync`, `ClientesSinCompraAsync`, `ActividadesPorVencerAsync` | CRM |

REP depende de CORE; los demás son integraciones opcionales. Ningún módulo conoce a REP. Todos reciben el alcance como dato y no leen la sesión. Dependencias nuevas: ninguna entre módulos de negocio (regla dura 3). **INV no consulta a COM**: «en tránsito» y «pendientes de recibir» son reportes distintos; la compra pendiente la compone COM, no INV.

## 7. Flujos

1. Igual que SPEC-REP-001 §7: valida permiso y filtros, pide a la consulta publicada, devuelve página o 202.
2. **Consolidado:** el central resuelve el alcance con `IAlcanceDeConsulta`, consulta por sucursal y arma `frescura` con el `aplicadoHasta` que SYN guarda. Lee en una sola transacción de solo lectura con vista consistente.
3. **Tablero:** cada tarjeta llama al mismo método que su reporte; no hay una segunda definición.

## 8. Validaciones

- Periodo máximo de consulta en línea: el parámetro de SPEC-REP-001; el consolidado puede usar uno más bajo (parámetro `rep.consolidado.dias_maximos`, valor pendiente de dato, DN-R-10; pasado el límite, el consolidado corre en segundo plano).
- Una moneda: MXN (DEC-116). Un documento en otra moneda no entra a un total (DN-23 de V1-b).
- Divisor cero en cualquier razón: `null`, nunca 0 ni error.
- Los reportes «al momento» no aceptan periodo; los de periodo lo exigen.

## 9. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Evento atrasado del central | Se recalcula el día afectado en `rep_resumen_diario`; el siguiente consulta ya lo trae |
| Sucursal sin conexión | Su dato se muestra con su hora y aparte; no se suma como cero |
| Exportación fallida o consolidado muy grande | Como SPEC-REP-001 §9: 202, estado de error con motivo, reintento |
| Corrección de un documento ya consolidado | Llega por evento de cancelación o devolución con su fecha; el reporte no edita nada |

## 10. Seguridad y pruebas

- Solo lectura (BR-REP-001); costos y márgenes omitidos sin `cat.costo.consultar`; aislamiento por empresa en el central (SPEC-SYN-003 §5, PS-54); hojas exportadas sin fórmulas ejecutables (PS-44).
- Permisos nuevos: `rep.compras.consultar`, `rep.pagar.consultar`, `rep.crm.consultar` (por rol, como punto de partida: `rep.compras.consultar` y `rep.pagar.consultar` como `rep.inventario.consultar` y `rep.caja.consultar`, DN-R-03; el negocio ajusta; esos dos se agregan a `permisos.md` al programar). `rep.crm.consultar` ya está en `permisos.md` con los roles de `crm.actividad.consultar_todas` (SC-035, DEC-243).
- Cada reporte contra un conjunto conocido: **CP-REP-55** compras por proveedor = suma de recepciones menos devoluciones; **CP-REP-56** pendientes = ordenado − recibido; **CP-REP-57** antigüedad por rangos con documentos en cada frontera; **CP-REP-58** consolidado de dos sucursales = suma de sus reportes locales, con una atrasada que sale aparte; **CP-REP-59** traspaso con diferencia: lo dañado aparece una vez; **CP-REP-60** indicador con divisor cero devuelve `null`; **CP-REP-61** sin `cat.costo.consultar` no viajan costos.
- Mutaciones que deben morir: quitar el filtro de sucursal o empresa; sumar una sucursal atrasada como cero; contar dos veces una devolución; invertir el signo del saldo a favor; incluir una orden cancelada en pendientes.
- Volumen: 200,000 saldos y 50,000 documentos por pagar, como SPEC-REP-001 §11.

## 11. Plan técnico (orden propuesto)

| Paso | Contenido | Depende de |
|---|---|---|
| 1 | Consultas de COM y FIN (§5.1) y sus reportes | SPEC-COM-002 y FIN-002 aprobadas y construidas |
| 2 | Consultas de INV y reportes de §5.2 | SPEC-INV-003 construida |
| 3 | Indicadores de taller V1 | OC de taller cerradas (E2); calendario (DN-R-04) |
| 4 | Indicadores de CRM | SPEC-CRM-002 (por redactar) |
| 5 | Consolidado y `rep_resumen_diario` | SYN-002 con los eventos de §13.2 y SYN-003 |
| 6 | Tablero ejecutivo y pantallas | Todos los anteriores |

Archivos: cada módulo agrega su `ConsultasParaReportes.cs` (reserva por módulo, regla de exclusividad); REP, sus rutas y pantallas. Migraciones: `rep_resumen_diario` y permisos. Índices solo tras `EXPLAIN` (SPEC-REP-001 §6.1).

## 12. Preguntas abiertas

Dudas de negocio resueltas por DEC-239 con la recomendación de cada una: DN-R-01 consolidado en el central; DN-R-03 permisos como punto de partida; DN-R-05 sin mano de obra en V1; DN-R-06 N libre; DN-R-07 sin metas; DN-R-09 sin envío por correo en V1.

**Pendiente de dato (sin valor inventado):** rangos de días de antigüedad (DN-R-02); calendario laboral del taller por sucursal (DN-R-04); umbrales y tarjetas por rol del tablero (DN-R-08); `rep.consolidado.dias_maximos` (DN-R-10). Sin el dato, el reporte responde el error que su sección indica o no pinta alerta.

Dudas técnicas:

- **T1.** ¿`rep_resumen_diario` hace falta o bastan consultas directas a los eventos aplicados? Medir con 5 sucursales y un año de ventas antes de crearla.
- **T2.** Los eventos de §13.2 de SPEC-SYN-002 (líneas de venta, pagos, FIN, COM) y los de INV de §13.3 deben estar construidos antes del paso 5; hoy no lo están (enmienda propuesta en SC-032).
- **T3.** Si el consolidado corre en el central, REP debe poder ejecutarse en «modo central» con el mismo código (DEC-037); confirmar con el ADR de modo central.
- **T4.** `IConsultasCartera` y `IConsultasPorPagar`: ¿una interfaz o dos?

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-06 | Aprobada, DEC-239 |
