# Escenarios especiales de la base DEMO (SPEC-DEMO-001 §5, encargo §8; IT-444)

Todos los escenarios pasan por las rutas reales, con sesión, permiso, idempotencia y bitácora. Los **rechazados** no dejan documento. Lo que
responde el servidor queda en `rechazos-esperados.json`, en la carpeta de salida de `generar`, con estos campos: escenario, ruta, estado y código
esperados, estado y código obtenidos, `cumple` y nota. La prueba `HistorialReducidoPruebas` exige `cumple = true` en todos.

| Escenario | Tipo | Resultado esperado | Cómo se genera (código) |
|---|---|---|---|
| Producto agotado / bajo mínimo | Rechazado | `POST /pos/ventas` responde 422 `BR-VEN-003` (faltante sin decidir: así aplica la caja BR-INV-006) y no crea documento. Si el plan no tiene producto agotado, el escenario queda como no cumplido. El producto aparece en resurtido (`/inv/resurtido`), porque sus mínimos vienen de D1 | Último día, caja 1, un producto sin existencia en piso ni bodega (`Escenarios.DeCajaAsync`) |
| Producto inactivo | Rechazado | 422 `ven.concepto.inactivo` y sin documento | Uno de los productos desactivados en D1 |
| Descuento | Válido | Con dos reglas de producto superpuestas (10 % y 15 %), `POST /ven/precios/calcular` aplica 15 %, nunca 25 % | El administrador crea las dos reglas con dos horas de vigencia |
| Varios métodos de pago | Válido | Pagos = total. La tarjeta lleva referencia sin número de tarjeta; el efectivo da cambio | Historial: una de cada tres ventas de contado (`OperacionesDeCaja.VenderAsync`) |
| Operación sin permiso | Rechazado | 403 `core.permiso.denegado`, con bitácora | El cajero intenta `POST /inv/ajustes` |
| Caja cerrada / día anterior | **No se genera** | 422 `pos.turno.de_dia_anterior` | Necesita un turno que cruce de día, y eso va contra R3 (cada día corta sus turnos) y contra RC-08 del validador. Lo cubren las pruebas de POS del producto |
| Devolución parcial y total | Válido | Inventario y caja revierten. La venta queda con `importe_devuelto` | Historial, días pares: una pieza de una venta de contado de la caja 1; cada diez días, la venta completa. Pide autorización (428) y la aprueba el gerente (`/core/autorizaciones/{id}/aprobar`) |
| Compra con recepción parcial | Válido | La compra queda `parcial` y el inventario sube lo recibido. La segunda recepción llega dos días después | Historial: una de cada tres compras (`OperacionesDeAlmacen`) |
| Diferencia en corte | Válido, con autorización | 428 reservado; el gerente autoriza con motivo y el corte se repite con `autorizacionId` | Historial: la caja 1 declara 20 de faltante cada quince días, desde el día 5 (solo se autoriza esa diferencia: `pos.corte.autorizar_diferencia` por exactamente 20; otra cualquiera hace fallar la corrida, y cada aprobación queda en `generacion.log`. RC-12 rehace el esperado de cada corte con las operaciones del turno) (5 cortes en 75 días) |
| Usuario inactivo | Rechazado | 401 `core.sesion.credenciales_o_acceso_no_validos` con la contraseña correcta, y motivo `usuario_desactivado` en `core_sesion` | `demo.vendedor2`, que D1 dejó desactivado. Como un desactivado no admite restablecer contraseña, el administrador lo reactiva, le restablece la contraseña y lo desactiva otra vez |
| Dispositivo no autorizado | Rechazado | 403 `core.sesion.dispositivo_no_autorizado` | Último día: se da de alta, se activa y se suspende «DEMO PC Suspendida» (su llave solo vive en memoria). Después intenta abrir sesión |
| Duplicado por idempotencia | Válido | Misma clave y mismo cuerpo dan la misma respuesta y un solo documento | Último día: la misma `POST /pos/ventas` dos veces |
| Operación cancelada | Válido | La venta queda `cancelado`, con su cancelación. El inventario se compensa y el pago se reembolsa | Historial, días nones: cancelación de una venta de contado de la caja 1, con autorización del gerente |

## Otras operaciones del historial (no son escenarios)
- Ventas a crédito: una diaria, con cliente con línea de crédito.
- Abonos: por caja (`POST /pos/cobros`, `fin.abono`) cada tres días; el excedente va a saldo a favor.
- Arqueo diario de la caja 1.
- Retiros: el gerente opera la caja 2 un día de cada cinco y retira 500 a caja fuerte. Los retiros exigen `pos.movimiento.autorizar_retiro`, que el cajero no tiene.
- Ajustes, mermas, tres traspasos de bodega a piso y un conteo cíclico. Los aplica el gerente.
- Facturas de proveedor y pagos semanales; los registra el administrador, que es el único con esos permisos en las semillas.
- CRM: 20 prospectos, 15 oportunidades (ganadas, perdidas y abiertas), una tarea diaria y una interacción cada dos días.

Reanudación a media jornada: el día cortado se repite con las mismas claves; las operaciones que pidieron autorización se reenvían y el servidor las resuelve sin duplicar (CP-DEMO-204 M6).

## Taller (SPEC-DEMO-001 §2 bis, DEC-269; IT-583)

Todo por rutas reales con el reloj de generación (`Historial/OperacionesDeTaller.cs`); datos inventados; sin citas. Maestros (`MaestrosDeTaller.cs`): un tipo de unidad, 12 unidades `DEMO-U01..12` de los clientes con crédito, dos técnicos (`demo.mecanico1`, `demo.mecanico2`), cuatro bahías, tres servicios de mano de obra con precio y vigencia de presupuesto de 15 días. Personal: `demo.asesor` recibe, presupuesta, cierra y entrega; `demo.jefetaller` asigna, crea actividades, termina el trabajo y devuelve sobrantes; el mecánico diagnostica e inicia/termina; `demo.almacenista` entrega refacciones; `demo.gerente` libera calidad y autoriza; `demo.cajero1` cobra anticipos y documentos en la caja 1 (entran al corte).

Una orden por día. La mañana (tras la segunda venta) la abre, fija la promesa al día siguiente 18:00, registra la aceptación, asigna diagnóstico, registra el hallazgo, presupuesta (mano de obra + refacción), envía, registra la decisión del cliente, asigna responsable, entrega la refacción (salida contra la reserva) e inicia el trabajo; la tarde (tras la novena venta) termina, pasa calidad, cierra (documento de VEN surtido por origen, sin mover inventario), cobra y entrega con garantía (30 días mano de obra, 90 la refacción).

| Escenario | Cuándo | Resultado esperado |
|---|---|---|
| Etapas del tablero | Las 10 últimas órdenes (día `fin` hacia atrás) | `recibida`, `en_diagnostico`, `presupuestada`, `autorizada`, `en_espera_refaccion` (refacción agotada), `en_proceso` (actividad pausada), `en_control_calidad`, `lista_entrega` (por cobrar), `rechazada` y `en_proceso` con complementario enviado |
| Retrasadas | Las abiertas con promesa vencida al final | Alerta `retraso` en el tablero |
| Cancelación | Día del historial (índice) terminado en 3 | El cliente se retira con el presupuesto enviado sin contestar: la orden se cancela (autorización del gerente si la pide) y la versión queda descartada; una orden `rechazada` no se cancela (tabla B) |
| Autorización parcial | Día del historial (índice) terminado en 1 | Una refacción rechazada: nace la recomendación pendiente (`tal_hallazgo` recomendación abierta) |
| Anticipo | Día del historial (índice) terminado en 5 | Anticipo de 500 en caja con origen `tal.orden`; se aplica al cierre |
| Complementario | Día del historial (índice) terminado en 7 | Presupuesto complementario autorizado; su refacción se entrega |
| Reingreso por garantía | Día del historial (índice) terminado en 9 | La unidad regresa; la refacción se cambia sin cobrar (`tal_consumo_no_cobrado` garantía, 428 que autoriza el gerente) |
| Devolución de sobrante | Órdenes entregadas de días pares (2 piezas) | Una pieza regresa al almacén (compensa la salida) |
| Historial por unidad | Siempre | Cada unidad recibe varias órdenes en los 75 días (expediente) |

Comprobación (`validar`): **RC-14** exige al menos una fila por escenario (34, lista en `ReglasDeConsistencia.EscenariosDelTaller`; con historial corto solo los que caben en sus días, p. ej. 14 con 7 días) y **RC-15** que el consumo de cada refacción sea entregas − devoluciones y que cada entrega o devolución tenga su movimiento de INV con la misma cantidad y sentido. RC-05 sigue exigiendo existencia = suma de movimientos. RC-04 admite el documento del taller por cobrar solo sin cobros y con la unidad sin entregar, y exige pagado + anticipos aplicados ≤ total (VEN no suma el anticipo en `importe_pagado`).

Pendiente al unir IT-580 (seguimiento CRM) e IT-581 (indicadores): comprobar que el seguimiento muestra los presupuestos presupuestados y las recomendaciones abiertas, y que los indicadores cuentan las órdenes abiertas, terminadas, pendientes de autorización y el cumplimiento de fechas con estos datos.
