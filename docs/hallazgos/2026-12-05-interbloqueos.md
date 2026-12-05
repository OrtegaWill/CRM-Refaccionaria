# Auditoría por lectura: interbloqueos y esperas agotadas (2026-12-05)

Alcance: venta, cobro, inventario, compras, crédito y finanzas en `main` (4f33a556). Solo lectura, sin compilar ni correr.
Antecedente: el «menor» de `IT-293-revision.md` (tres reversas sobre la misma operación, la primera se revierte y InnoDB elige víctima).

## Cómo reintenta hoy la plataforma

- `Compartido/Datos/ReintentoDeOperacion.cs:61-85`: 3 intentos ante 1213/1205; si la transacción ya es de otro, no reintenta (`:65-68`). Agotado, **relanza**.
- `Anfitrion.Sucursal/Idempotencia/IdempotenciaMiddleware.cs:205` lo envuelve todo y, agotado, responde 409 `core.operacion.reintentable` (`:300-314`).
  Pero solo actúa si la ruta es `.Idempotente()` **y** la petición trae `Idempotency-Key` (`:50-53`). La clave es opcional según el contrato (`AccesoPorRuta.cs:60`, «La ruta acepta»).
- INV y COM traducen el agotado a 409 `.reintentable` por su cuenta (`Inventarios.Aplicacion/Reintentos.cs:33`, `Compras.Aplicacion/Comun.cs:111`).
- `Anfitrion.Sucursal/Errores/ManejoErroresMiddleware.cs:88-102` no distingue 1213/1205: todo lo que llega ahí sale como **500 `ERR-INTERNO`**.

## H1. Sin `Idempotency-Key`, un 1213/1205 en caja o crédito es un 500 sin reintento (media)

Estas rutas no tienen reintento propio: lo dejan todo al filtro, que sin clave no actúa.
- `Caja.Api/RutasDeTurnos.cs:68` → `Movimientos.cs:52` (turno `FOR SHARE`/`FOR UPDATE` en `:82`).
- Apertura `Turnos.cs:30`, arqueo `Cortes.cs:143`, corte `Cortes.cs:208`, reapertura `Cortes.cs:461`, ventas en espera `VentasEnEspera.cs:54,199` y cajas `Cajas.cs:76,146`.
- Línea de crédito: `Finanzas.Api/RutasDeCreditos.cs:32` → `Lineas.cs:42`, con el candado del cliente (`Finanzas.Aplicacion/Libro.cs:66-69`).

Escenario demostrable, la espera sobre llave repetida (el mismo patrón del menor de IT-293):
1. Un cajero tiene dos aperturas de turno simultáneas, en las cajas A y B (`Turnos.cs:43` bloquea cada caja, así que no se esperan entre sí).
2. Las dos insertan en `pos_turno`, en la llave única `uq_pos_turno_usuario_abierto_id` (`Turnos.cs:71-79`).
3. La segunda espera el candado compartido de la llave repetida de la primera.
4. Si la primera se revierte con dos o más esperando (por ejemplo, falla la bitácora o el evento), InnoDB elige víctima: 1213. Sin clave no hay reintento y la respuesta es 500.

Lo mismo ocurre con cualquier 1205: un corte (`Cortes.cs:292`, `FOR UPDATE` del turno) que tarde más que `innodb_lock_wait_timeout` frente a un retiro (`Movimientos.cs:82`).

No hay confirmación a medias, porque la base revirtió completa. Pero el cliente recibe un error interno donde le corresponde «reintentable». La pantalla siempre manda la clave (`pos.servicio.ts:62`), así que lo afectado son los clientes de la API y las integraciones.

## H2. Con reintento propio pero sin clave, el agotado también es un 500 (baja)

Estas rutas abren su propio `ReintentoDeOperacion`, pero no traducen el agotado:
- Cobro y venta POS: `Caja.Api/RutasDeCobros.cs:46,67,79,83`. Reembolso: `RutasDeReembolsos.cs:59`.
- VEN: `RutasDeVentas.cs:100`, `RutasDeCorrecciones.cs:108,120,161`, `RutasDeAnticipos.cs:65,84` y `RutasDeCotizaciones.cs:42`.
- FIN: saldos iniciales, `SaldosIniciales.cs:309,1025`. Es el caso exacto del menor de IT-293.

Tras 3 interbloqueos seguidos, la excepción llega a `ManejoErroresMiddleware` y sale 500. INV y COM, en cambio, responden 409.

## Corrección mínima (una sola, cubre H1 y H2)

En `ManejoErroresMiddleware.cs`, antes del 500 genérico:
```csharp
catch (Exception ex) when (ErroresDeBloqueo.Es(ex) && !contexto.Response.HasStarted)
    // 409 conflicto, ErrorRegla("core.operacion.reintentable", ...), igual que IdempotenciaMiddleware.cs:313-314
```
Opcional para H1: envolver en `ReintentoDeOperacion.EjecutarAsync` las rutas de caja y crédito listadas, como ya hace `RutasDeCobros.cs:46` (comentario IT-145).

## Prueba

Integración con MySQL compartido; el patrón ya existe en `ReintentoDeOperacionPruebas.cs:102,413`.
1. Una conexión aparte toma `SELECT … FROM pos_turno WHERE id = @t FOR UPDATE` y la retiene.
2. Con `SET SESSION innodb_lock_wait_timeout = 1` en la conexión de la operación, se hace `POST /pos/turnos/{t}/movimientos` (retiro) **sin** `Idempotency-Key`.
3. Se espera 409 `core.operacion.reintentable`, ningún `pos_movimiento_caja` ni bitácora, y que el reintento con el mismo `movimientoId` cree uno solo.

Debe morir esta mutación: quitar el `catch` nuevo devuelve 500.

## Revisado sin hallazgo (órdenes consistentes)

- Dinero: turno → documento → anticipo → FIN → folio (`Anticipos.cs:83`, `Cobros.cs:249`, `Reembolsos.cs:29`).
- Venta: `ConfirmarVenta.cs:19`. Correcciones: `CancelarVenta.cs:15` y `DevolverVenta.cs:16`.
- FIN: candado del cliente → línea → documentos → saldos, por identificador (`Libro.cs:33`, `SaldosFavor.cs:48`). Tarea de vencidos: `Tareas.cs:165`.
- INV: costo → saldo por identificador (`Libro.cs:99`); almacén `FOR SHARE` (`:162`) frente a `Almacenes.cs:187`.
- Caja: reapertura turno → caja (`Cortes.cs:476,498`) frente a apertura caja → insertar (`Turnos.cs:43`). Sin ciclo, porque la apertura no toca la fila del turno cerrado.
- CORE forma de pago `FOR UPDATE` → turnos `FOR SHARE` (`Catalogos.cs:160,196`). Sin ciclo, porque no hay llave foránea entre módulos hacia `core_forma_pago`.
