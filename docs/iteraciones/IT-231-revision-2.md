# IT-231 — Segunda revisión (DEC-170, dinero)

- **Revisor:** sesión distinta de la del programador; 2026-12-04. Ciclo 1 de 2.
- **Alcance del encargo:** solo lectura, sin compilar ni correr pruebas. Diff `main...HEAD` (base `e31c745d`, HEAD `aa7e498e`), ficha y SPEC-FIN-001 §14.
- **Veredicto: PASA.**

## Comprobaciones

| Punto | Resultado | Dónde |
|---|---|---|
| Reserva | PASA. Todo en `fin/0003`, `Modulos/Finanzas/`, sus pruebas, `catalogo-api.md` (solo rutas FIN) y la ampliación de `ModulosDeNegocioPruebas.cs` (solo permisos y eventos FIN). El cambio a SPEC-FIN-001 (commit `62ab3e3d`) es posterior al cierre del programador y atiende su pendiente al coordinador | — |
| Doble carga | PASA. Error de fila `ya_cargado` contra partidas vivas; repetidas en el archivo; respaldo de la llave única `vivo` (empresa, cliente, tipo, referencia) | `SaldosIniciales.cs:592-622`; `0003_saldos_iniciales.sql` `uq_..._vivo` |
| Concurrencia | PASA. Candado `fin_cliente_candado` por cliente en orden antes de leer saldos y repetidas; transacción READ COMMITTED (`ConexionOperacion.cs:109`), así la segunda carga ve lo confirmado. Prueba real con 2 cargas, 3 ventas y 3 abonos simultáneos: 201 + 422 | `SaldosIniciales.cs:410-419`; `SaldosInicialesPruebas.cs:479` |
| Aplicar sin simulación o con total distinto | PASA. Exige huella = SHA-256 del archivo enviado y una simulación sin errores de la misma empresa y fecha de corte; totales y cuentas comparados al centavo con lo recalculado bajo candado; nada se escribe | `SaldosIniciales.cs:397-404`, `:440-445`; CA_SI_2 |
| Reversa y compensación | PASA. No borra ni edita importes: cancelación en el libro (`libro.AplicarAsync`) y uso que agota el saldo a favor; la partida solo cambia de estado. Solo lo intacto (aplicaciones vigentes no compensadas), con candados cliente → carga → partidas → documentos; versión optimista; operación repetida detectada | `SaldosIniciales.cs:1049-1104`, `:1135-1160`; R9 |
| Aislamiento | PASA. Empresa y sucursal del `Actor` de la sesión en todo INSERT y SELECT; joins con `empresa_id`; campos `empresaId/sucursalId` del multiparte ignorados | R5_R12, R9_R12 |
| Permisos y bitácora | PASA. Las 6 rutas con `fin.saldo_inicial.cargar`; reversa con autorización `autorizar_reversa` ligada a acción, documento (carga o partida) e importe vigente. Bitácora: una por aplicada, fallida (transacción propia) y reversa; sin una por fila | `RutasDeSaldosIniciales.cs:30-38`; `SaldosIniciales.cs:1122-1126`, `:449`, `:745`, `:1186` |
| Redondeos | PASA. Solo punto decimal, sin signo ni miles, máx. 2 decimales, tope 999,999,999,999.99 por fila y por suma (cabe en DECIMAL(14,2)); comparación exacta en `decimal` | `SaldosIniciales.cs:357-358`, `:421` |
| Crédito disponible y vencido | PASA. El cargo es un `fin_documento_cobrar` más con `vence` del archivo: cuenta en saldo, `disponible` 0 al exceder, autorización de excedente por vencido y aviso diario; la reversa deja saldo 0 y estado `cancelado`. Verificación diaria compara partidas contra documentos y saldos a favor | CA_SI_3; `Tareas.cs` `CompararSaldosInicialesAsync` |

## Menores (no bloquean)

1. `fin.aplicacion.registrada` en la reversa sale uno por cliente (`SaldosIniciales.cs:1167-1170`); SPEC-FIN-001 §5.1 aún dice «una vez por llamada» y §14.4 solo se precisó para `fin.saldo_favor.movido`. Precisarlo en la especificación (coordinador).
2. Reversa de una carga cuyas partidas ya se revirtieron una a una: queda `revertida` con autorización de importe 0 y sin `reversa_operacion_id` guardado, así que repetir la misma operación responde `transicion_invalida` en lugar de `operacion_repetida` (`SaldosIniciales.cs:1057-1071`). La `Idempotency-Key` de la ruta lo cubre.

## No verificado

- Mutaciones: el encargo pide no compilar; no corrí ninguna. El programador reporta las 7 de la ficha muertas por aserción.
- Pruebas y CI: no corridas aquí; sin push no hay `gh pr checks`.
- Caso 20 con volumen de cartera y muchos clientes; T-SI-4 en REP (fuera de esta iteración).

Limpieza: sin procesos ni contenedores propios.
