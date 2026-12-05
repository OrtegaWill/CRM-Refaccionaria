# IT-231 — Revisión acotada (revisor, ciclo 1 de 2)

**Veredicto: PASA** (revisión por lectura sobre `aa7e498e` contra `main`; sin compilar ni correr pruebas). Falta la CI (Linux y Windows) antes de fusionar.

## Comprobado
- **Reserva:** los 25 archivos del diff están en la reserva o en su ampliación (`ModulosDeNegocioPruebas.cs`); el cambio de SPEC-FIN-001 (§5.1 y §14.4, eventos de saldo a favor uno por cliente) es la corrección del coordinador (`62ab3e3d`).
- **Migración `fin/0003`:** coincide con §14.3 (columna de origen y verificaciones, dos tablas, llave `vivo` con `revertida = 0`, sin semillas, privilegios sin borrado); columnas de cuentas esperadas y `resumen_clientes` añadidas, sin conflicto con la especificación.
- **Aislamiento:** empresa y sucursal salen de la sesión; las consultas nuevas filtran `empresa_id` (cargas, partidas, uniones, pendientes, verificación, reportes). Transacción en READ COMMITTED: lo leído tras el candado ve lo confirmado (R13).
- **Autorización:** reversa ligada a `fin.saldo_inicial.autorizar_reversa`, tipo y id de carga o partida, e importe vigente; permisos nuevos solo para Administrador de empresa.
- **Contrato contra la pantalla (IT-225):** rutas, campos del multiparte, objeto carga, resumen, partidas con `version`, `pendientes`, `calculado`/`esperado`, cuerpo de reversa, tipo de motivo, marcas en por cobrar, estado de cuenta y saldos a favor: coinciden.
- **Mutaciones:** no repetidas. La tabla del programador (7, todas por aserción) es coherente con lo que afirman las pruebas leídas.

## Bloqueantes
Ninguno.

## Menores
1. `Pruebas/Integracion/Finanzas/SaldosInicialesPruebas.cs` (`RevertirAsync`): ninguna prueba afirma el cuerpo del 428 (`accion`, `documentoTipo`, `documentoId`, `valorSolicitado`, `motivoRequerido`). El código es correcto (`Finanzas.Aplicacion/SaldosIniciales.cs`, `ExigirAsync` de la reversa), pero quitar el importe de la autorización probablemente sobreviviría. Conviene agregar la aserción.
2. `SaldosIniciales.cs` (consulta `reversa_operacion_id`): el mismo `operacionId` en dos reversas simultáneas de cargas distintas y clientes distintos no se serializa ni tiene llave única. Caso muy improbable.
3. Caso 20 medido sin volumen de cartera (5,000 filas, 2 clientes); REP aún no muestra `SaldoDeSaldosIniciales` (T-SI-4).
4. `bibliotecas/nucleo/finanzas/finanzas.tipos.ts:64` (frontend, fuera de la reserva): `documentoVentaId` sigue sin admitir nulo.
5. El encabezado de §14 aún dice «Propuesta, pendiente de aprobación» aunque la ficha cita DEC-207.

## No verificado
Build, pruebas y mutaciones (se toman las cifras de la ficha); CI y Windows.

Limpieza: sin procesos ni contenedores propios.
