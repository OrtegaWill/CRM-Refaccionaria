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

Reanudación a media jornada: las autorizaciones ya usadas se guardan por paso en `autorizaciones-usadas.json` (carpeta de salida), para reenviar el mismo cuerpo con la misma clave. Reanudar exige la misma carpeta de salida.
