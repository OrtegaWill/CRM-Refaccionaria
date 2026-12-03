# Módulo Caja (POS) — resumen

Servidor de la caja: cajas, turnos, movimientos, arqueo, corte, reapertura, venta con cobro, cobro de documentos y ventas en espera (SPEC-POS-001). Proyectos: `Caja.Dominio` (reglas puras), `Caja.Contratos` (permisos, eventos, declaración), `Caja.Aplicacion` (casos de uso con SQL directo), `Caja.Api` (rutas bajo `/api/v1/pos`).

## Rutas
- Cajas: `GET/POST /cajas`, `GET/PUT /cajas/{id}`.
- Turnos: `POST /turnos`, `GET /turnos`, `GET /turnos/actual`, `GET /turnos/{id}`, `POST /turnos/{id}/movimientos` (y `GET`), `/arqueo`, `/corte`, `/reabrir`.
- Cobro: `POST /ventas` (confirma en VEN y cobra, una transacción), `POST /cobros` (documento pendiente), `GET /pagos/{pagoId}`, `GET /pendientes-cobro`, `GET /comprobantes/{documentoId}`.
- Ventas en espera: `/ventas-espera` (crear, listar, leer, recuperar con DELETE).
- Mutaciones con `Idempotency-Key`; permisos en `PermisosDeCaja` (turno abrir, movimiento, corte, autorizar diferencia, reabrir, cobro).

## Contratos
- Ofrece: ninguno en proceso (nadie depende de POS); eventos `pos.*` (ver `EventosDeCaja`).
- Usa: `IConfirmacionVentas`, `IConsultaDeDocumentos`, `IPagosDeDocumento` (VEN), `IFormasDePago`, `IAutorizaciones`, `IParametros`, `IUsuarios`, `IPermisos`, `IZonaDeLaSucursal` (CORE). FIN es opcional.

## Tablas (migración `database/migrations/pos/0001`)
`pos_caja`, `pos_turno`, `pos_movimiento_caja`, `pos_corte`, `pos_corte_forma`, `pos_corte_intento`, `pos_pago`, `pos_venta_espera`. Toda consulta lleva `empresa_id` y `sucursal_id` de la sesión.

## Orden de bloqueos
Cobro y movimiento: turno `FOR SHARE` (se busca sin bloqueo y se bloquea por llave primaria); después VEN bloquea el documento. Corte y reapertura: turno `FOR UPDATE`; la reapertura además bloquea la caja. El corte espera a cobros en vuelo o los deja fuera completos. No invertir el orden turno → documento.

## Reglas que conviene recordar
- Corte a ciegas: el esperado solo sale con `pos.corte.autorizar_diferencia` o con el turno cerrado.
- La autorización de la diferencia se liga a una huella del turno y de la diferencia con signo por forma fuera de tolerancia (`HuellaDeLaDiferencia`): un faltante no sirve para un sobrante, ni lo de un turno en otro.
- `declaraciones` cuenta los intentos desde la última apertura o reapertura (los intentos posteriores al último corte anulado).
- Un corte repetido (`corteId`) solo se devuelve a quien lo hizo y en su turno; para los demás es 404.
- Fondo y movimientos van a la forma de efectivo de clave menor, activa o no (`IFormasDePago.ClaveDeEfectivoAsync`): desactivarla con turno abierto no los pierde.
- Un `pagoId` repetido con otro importe, forma o referencia es 409 `pos.pago.ya_registrado`; una venta sin pagos (crédito o pendiente) repetida con otra clave devuelve la misma venta.
- La referencia de un pago no puede contener un número de tarjeta (13 a 19 dígitos, Luhn, con cualquier separador).

## Trampas
- Pruebas de integración: el marco de cobro (`MarcoDeCobro`) usa `Fallas` para inyectar fallos por paso; el fallo de idempotencia se prueba con un disparador de MySQL.
- Una consulta nueva a `pos_caja` sin `empresa_id` rompe el aislamiento: añadirlo siempre.
- Pendiente (IT-045): contrato del 428 y corte a ciegas.
