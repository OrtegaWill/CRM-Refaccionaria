# Finanzas (FIN)

Crédito a clientes, documentos por cobrar, abonos y saldos a favor (SPEC-FIN-001). Sin giro: nada fiscal ni automotriz.

## Rutas (`/api/v1/fin`, 8)
- `GET/PUT /creditos/{terceroId}`: línea de crédito (permiso `fin.credito.administrar`, idempotente).
- `GET /por-cobrar`, `/por-cobrar/estado-cuenta/{terceroId}`, `/por-cobrar/{id}`, `/abonos`, `/abonos/{id}`, `/saldos-favor`: consultas con sesión.

## Contratos
- Ofrece (`Finanzas.Contratos`): `ICredito` (validar y crear documento, folio, saldo, devolución, cancelación), `ISaldosFavor` (registrar, aplicar, revertir, consultar), `IAbonos` (registrar, revertir). Se llaman dentro de la transacción de VEN o POS.
- Usa: TER (`ITerceros`), CORE (parámetros, autorizaciones, motivos, folios, bitácora, eventos).
- Eventos: línea actualizada, crédito bloqueado, documento por cobrar registrado, aplicación registrada, abono revertido, saldo a favor movido.

## Tablas
`fin_cliente_candado`, `fin_linea_credito`, `fin_documento_cobrar`, `fin_abono`, `fin_abono_aplicacion` (libro), `fin_saldo_favor`, `fin_saldo_favor_aplicacion`, `fin_verificacion`. Migraciones `fin/0001` y `fin/0002` (declaradas con huella en `Pruebas/Arquitectura/Cuentas/CuentasDeFinanzas.cs`).

## Orden de bloqueos (único, sin ramas)
1. `LibroDeCobranza.BloquearClienteAsync`: fila de `fin_cliente_candado` (un solo `INSERT … ON DUPLICATE KEY UPDATE`), siempre, con o sin línea. Devuelve `ClienteBloqueado` (con la línea ya leída bloqueada).
2. Línea (dentro del mismo método). 3. Documentos por identificador. 4. Saldos a favor por identificador.
Documentos y saldos solo se bloquean con un `ClienteBloqueado` en la mano: nadie bloquea la línea por su cuenta. Lo toman: venta a crédito, alta y cambio de línea, folio, abono, reversa, cancelación, devolución, registrar/aplicar/revertir saldo a favor y el aviso diario.

## Trampas
- Una línea que nace en medio ya no abre otro camino: el candado es el mismo antes y después. No volver a bloquear `fin_linea_credito` directamente.
- `INSERT IGNORE` toma candado compartido y se interbloquea; se usa `ON DUPLICATE KEY UPDATE`.
- FIN no reintenta un 1213: sube como excepción. Las pruebas de orden retienen filas con una conexión aparte (`CandadoDelClientePruebas`, `OrdenDeBloqueosPruebas`).
- El saldo es derivado del libro (BR-FIN-004): solo `AplicarAsync` lo mueve.
- Bitácora de saldos a favor: la anota `SaldosFavorInternos.UsarAsync`, una entrada por saldo movido (`aplicar`, `revertir_aplicacion`, `revertir_abono`); quien lo llama no anota otra. La devolución anota `fin_documento_cobrar` / `devolucion`.
- El aviso de vencidos va cliente por cliente: una falla no detiene a los demás y la ejecución de `fin.credito.avisar_vencidos` queda fallida con los conteos.
- Una reversa que falla después de consumir la autorización revierte todo: la autorización queda disponible.

## Verificación tras migrar o restaurar (IT-127)

El comando `verificar-datos` pide a este módulo, por `IVerificacionDeDatos` (solo lectura): saldos contra su libro, huérfanas entre tablas `fin_` y folios de abono. Una tabla o relación nueva se agrega a su lista.

## Procesos abiertos para deshabilitar FIN (IT-224)

`ProcesosAbiertos.cs` implementa `IProcesosAbiertos`: documentos por cobrar no cancelados con saldo y saldos a favor con saldo, de todas las sucursales de la empresa.
