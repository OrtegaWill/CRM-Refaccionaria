# IT-338 — Revisión (DEC-170: concurrencia y contrato; cubre la acotada). Ciclo 1 de 2

**Veredicto: PASA** (commits 73f0284a y 0699483b).

- **Reserva:** PASA. Solo `ManejoErroresMiddleware.cs`, `Pruebas/Integracion/Caja/BloqueoSinClavePruebas.cs` (nuevo), `catalogo-api.md` (sección de errores) y la ficha. Ni `inv.`/`com.` ni el filtro de idempotencia cambian; `main` desde la base solo trae documentos.
- **Criterio (1213/1205 sin clave → 409 `core.operacion.reintentable`, sin efectos):** PASA. `BloqueoSinClavePruebas.cs:63` (1205 real con el turno retenido; 0/0/0 y reenvío 1/1/1) y `:86` (1213 inyectado → 409; 1644 → sigue 500). Literales propios; espera por sesión, sin `SET GLOBAL`.
- **Pruebas filtradas** (`BloqueoSinClave|ReintentosYSeries|Idempotencia`, Release, MySQL compartido, con candados): 36/36.
- **Mutación** (quitar el `catch` de `ManejoErroresMiddleware.cs:90-97`): muere limpia, 2 fallan con `ERR-INTERNO`, 1 pasa (el caso 500). El primer intento no compiló (IDE0005) y no se contó.
- **Peticiones con varias transacciones (sin clave):** no hay confirmación parcial que el 409 invite a repetir.
  - Cobro, venta POS, anticipos, abonos y reembolso (`RutasDeCobros.cs:46-83`, `RutasDeReembolsos.cs:59`): una sola transacción dentro de `ReintentoDeOperacion`.
  - Saldos iniciales (`SaldosIniciales.cs:309,1025`): igual. `GuardarFallidaAsync` (`:734`) solo corre con errores de validación, no ante un bloqueo.
  - Movimientos de caja (`Movimientos.cs:130`): la segunda transacción solo registra el rechazo, con la primera ya revertida.
  - Importación de terceros: `ReabrirAsync` reutiliza el mismo id tras «revertida por bloqueo» (`Terceros/Importaciones.cs:211-222`).
  - Bandeja (`BandejaDeSalida.cs:119`, `INSERT IGNORE`) y autorizaciones (`Autorizaciones.cs:291`, misma clave) no se duplican.
- **Menor (no bloquea; para la cola):** la importación de catálogo con `id` elegido por el cliente (`Catalogo/Importaciones.cs:341` y `:367`) confirma aparte su registro de avance y, tras un bloqueo, lo marca fallida. El 409 dice «vuelva a enviarla», pero el reenvío con el mismo `id` recibe 400 «Ya se usó». No aplica nada dos veces. Falta un `Reabrir` como el de terceros, o elegir un `id` nuevo.
- **Seguridad:** el 409 no expone detalles; el registro técnico usa `LogWarning` con la excepción y la correlación va en el encabezado. Sin secretos ni datos reales.
- **No verificado aquí:** la batería completa, el formato y Windows; quedan para la CI. La carga del servidor estaba por encima de 8.
- Limpieza: sin procesos ni contenedores propios.
