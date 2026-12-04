# Auditoría de dinero: POS, FIN y el dinero de VEN (2026-12-04)

Solo lectura, sin compilar ni ejecutar. Copia revisada: worktree `TANDA-E1B`, `src/backend/Modulos/{Caja,Finanzas,Ventas}`.
No repite lo anotado en `docs/huecos-pos-2026-12-03.md` ni en `docs/aceptacion/`.

## Hallazgo comprobado

**H1. Baja-media (concurrencia). El cobro de un documento pendiente toma los bloqueos en orden inverso al reembolso del mismo documento.**

- `Caja.Aplicacion/Cobros.cs:249` inserta los renglones de `pos_pago` del documento **antes** de bloquear `ven_documento`. Ese bloqueo lo toma `IPagosDeDocumento.AplicarAsync` en `Cobros.cs:259`, con `FOR UPDATE` en `Ventas.Aplicacion/Documentos.cs:281`.
- `Caja.Aplicacion/Reembolsos.cs:101-137` hace lo contrario. Primero VEN bloquea `ven_documento` (cancelar o devolver). Después `Reembolsos.cs:149` lee con `FOR UPDATE` los `pos_pago` de ese mismo documento, y esa lectura espera a cualquier renglón del documento que otra transacción haya insertado sin confirmar.
- Escenario: dos cajas, documento X pendiente con saldo. La caja A lo cobra y, al mismo tiempo, la caja B lo cancela o devuelve con reembolso. A ya tiene su renglón de `pos_pago` y espera `ven_documento`. B ya tiene `ven_documento` y espera el renglón de A. MySQL corta uno de los dos con un bloqueo mutuo (1213).
- Efecto: no se descuadra dinero (todo se revierte). Pero la ruta del cobro no reintenta: `Caja.Api/RutasDeCobros.cs:82` (y `:45` y `:78`, venta con cobro y abono) llama al caso de uso sin `ReintentoDeOperacion`. Reembolsos (`RutasDeReembolsos.cs:58`) y anticipos (`RutasDeCobros.cs:66`) sí reintentan. El contrato de FIN (`Finanzas.Contratos/Contratos.cs:11-13`) y `ConfirmarVenta.cs:17` dicen que el dueño de la transacción reintenta 1205/1213, y en esas tres rutas el dueño es POS. No verifiqué qué responde `IdempotenciaMiddleware` ante ese error.
- Se contradice además el orden escrito en `Reembolsos.cs:28-30` (turno → documento → … → pagos).
- Corrección sugerida (la decide el programador): bloquear el documento antes de insertar los pagos en `CobrarDocumentos`, como ya hace `CobrarAbonos`, y reintentar en las tres rutas de cobro.

## Revisado sin hallazgo

- **Permiso y bitácora:** las rutas de escritura de POS piden permiso (`RutasDeTurnos.cs`, `RutasDeCobros.cs`, `RutasDeReembolsos.cs`), y la de reembolsos pide el permiso de VEN según el tipo. Cada pago, reembolso, movimiento, corte y reapertura deja bitácora y evento dentro de la transacción. El retiro rechazado queda en bitácora aparte, por DEC-153. El corte fuera de tolerancia y la reversa de abono exigen autorización ligada a la acción, al documento y al importe (`Cortes.cs:336-368`, `Finanzas/Abonos.cs:379-390`). El crédito excedido o vencido también (`Credito.cs:132-152`).
- **Idempotencia:** el `pagoId`, el `movimientoId`, el `corteId` y el `abonoId` son llaves primarias. Repetir con otra clave da 409 o el mismo resultado, y no duplica el dinero. Repetir la cancelación con otros `pagoId` está cerrado (`Reembolsos.cs:85-94`). En devolución y anticipo, VEN responde 409 al repetir (`DevolverVenta.cs:90`, `Ventas/Anticipos.cs:392`) y POS revierte.
- **Aislamiento:** empresa, sucursal, turno y usuario salen de la sesión en todo el camino del dinero. Las consultas de FIN filtran por empresa, porque la cartera es de empresa. El pago solo lo consulta quien lo creó.
- **Orden de bloqueos en FIN:** candado del cliente → línea → documentos por id → saldos a favor por id. Es el mismo en registrar y revertir un abono y en crear el crédito (`Libro.cs:62-104`). El saldo se recalcula del libro (`Libro.cs:151-163`).
- **Redondeo:** las líneas van a 6 decimales y el documento se lleva a centavos una sola vez, con la mitad hacia arriba (`CalculadoraDePrecios.cs:124-145`, DEC-142). La devolución parcial ajusta la última unidad (`CalculoDeDevolucion.cs:53-54`). Los importes de entrada exigen dos decimales (`Caja.Dominio/Validacion.cs:10`, `ReglasDeFinanzas.cs:19`, `Ventas/Comun.cs:66`).
- **Observación sin defecto:** `IAbonos.RevertirAsync` (`Finanzas/Abonos.cs:259`) no tiene quien lo llame todavía. Sus pruebas de cableado faltarán cuando se exponga.
