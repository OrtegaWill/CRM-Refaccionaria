# Finanzas (FIN)

Crédito a clientes, documentos por cobrar, abonos y saldos a favor (SPEC-FIN-001). Sin giro: nada fiscal ni automotriz.

## Rutas (`/api/v1/fin`, 14)
- `GET/PUT /creditos/{terceroId}`: línea de crédito (permiso `fin.credito.administrar`, idempotente).
- `/saldos-iniciales` (SPEC-FIN-001 §14, permiso `fin.saldo_inicial.cargar`): plantilla, `POST` multiparte (simular y aplicar), lista, detalle paginado y reversa de carga o de partida (motivo `reversaSaldoInicial`, sin semilla, y autorización `fin.saldo_inicial.autorizar_reversa`).
- `GET /por-cobrar`, `/por-cobrar/estado-cuenta/{terceroId}`, `/por-cobrar/{id}`, `/abonos`, `/abonos/{id}`, `/saldos-favor`: consultas con sesión.

## Contratos
- Ofrece (`Finanzas.Contratos`): `ICredito` (validar y crear documento, folio, saldo, devolución, declarar abonos pasados a saldo a favor, cancelación), `ISaldosFavor` (registrar, aplicar, revertir, consultar), `IAbonos` (registrar, revertir). Se llaman dentro de la transacción de VEN o POS.
- Usa: TER (`ITerceros`), CORE (parámetros, autorizaciones, motivos, folios, bitácora, eventos).
- Eventos: línea actualizada, crédito bloqueado, documento por cobrar registrado (versión 2: `origenTipo` y `referenciaAnterior`), saldo inicial aplicado y revertido, aplicación registrada, abono revertido, saldo a favor movido.

## Tablas
`fin_cliente_candado`, `fin_linea_credito`, `fin_documento_cobrar`, `fin_abono`, `fin_abono_aplicacion` (libro), `fin_saldo_favor`, `fin_saldo_favor_aplicacion`, `fin_verificacion`, `fin_saldo_inicial_carga`, `fin_saldo_inicial_partida`, `fin_saldo_inicial_reversa_operacion`, `fin_devolucion_de_abono`. Migraciones `fin/0001` a `fin/0007` (la última solo agrega índices) (declaradas con huella en `Pruebas/Arquitectura/Cuentas/CuentasDeFinanzas.cs`).

## Orden de bloqueos (único, sin ramas)
1. `LibroDeCobranza.BloquearClienteAsync`: fila de `fin_cliente_candado` (un solo `INSERT … ON DUPLICATE KEY UPDATE`), siempre, con o sin línea. Devuelve `ClienteBloqueado` (con la línea ya leída bloqueada).
2. Línea (dentro del mismo método). 3. Documentos por identificador. 4. Saldos a favor por identificador.
Documentos y saldos solo se bloquean con un `ClienteBloqueado` en la mano: nadie bloquea la línea por su cuenta. Lo toman: venta a crédito, alta y cambio de línea, folio, abono, reversa, cancelación, devolución, registrar/aplicar/revertir saldo a favor y el aviso diario.

## Trampas
- El filtro `vencidos` de `GET /por-cobrar` compara `vence < DATE_SUB(hoy, INTERVAL gracia DAY)`: no vuelvas a aplicar funciones a la columna (perdería el índice). «Hoy» es la fecha local de la sucursal.
- Índices de orden (`fin/0007`): por cobrar `(empresa_id, vence, fecha_documento, id)` y `(empresa_id, estado, vence, fecha_documento, id)`; abonos `(empresa_id, creado_en, id)`. `CarteraIndicesPruebas` copia el texto de las consultas y revisa los planes. Siguen creciendo con el histórico: los conteos de la lista, y `vencidos=true` sin `estado` recorre los pagados antiguos. La lista de abonos todavía arma cada renglón por separado (N+1 de consultas-pos C5).
- Un abono no se revierte si alguno de sus documentos tiene fila en `fin_devolucion_de_abono` (422 `fin.abono.devuelto_a_saldo_favor`; DEC-219, H-45 A; DEC-228). La fila la declara VEN en la devolución (`DeclararAbonosASaldoFavorAsync`): FIN no puede deducirlo solo. La comprobación de las dos partes va bajo el candado del cliente. Las devoluciones anteriores a `fin/0006` no están declaradas.
- La autorización de crédito excedido (`fin.credito.autorizar_excedente`) no se liga al identificador de la venta sino a una huella: primeros 16 bytes de SHA-256 de `acción|documentoVentaId|terceroId` (`Credito.DocumentoDeAutorizacion`; DEC-219, H-48 A, IT-353). Cambiar de venta o de cliente exige otra autorización; no busques la solicitud por el identificador de la venta.
- Saldos iniciales: la carga toma el candado de todos sus clientes en orden de cliente y después, en la reversa, la carga, las partidas, documentos y saldos. La carga `fallida` se escribe en una operación propia (`FabricaDeOperaciones`) porque la de la petición se revierte.
- Un saldo inicial es un documento por cobrar sin `documento_venta_id` (`origen_tipo = 'fin.saldo_inicial'`): nunca supongas que hay venta.
- El `operacionId` de una reversa de saldos iniciales queda en las partidas que revierte y, si es de carga entera, en `fin_saldo_inicial_carga.reversa_operacion_id` (`fin/0004`, único por empresa). La repetición se busca en las dos tablas. Entre reversas simultáneas de cargas distintas la unicidad la da la llave primaria de `fin_saldo_inicial_reversa_operacion` (`fin/0005`): se inserta tras la autorización y antes de cualquier efecto; la que pierde responde `operacion_repetida` y revierte todo.
- El cuerpo del 428 no trae `documentoTipo` ni `documentoId` (middleware común): se leen en `GET /core/autorizaciones/{solicitudId}`.
- La reversa de saldos iniciales llama a `UsarAsync` con `anotar: false`: anota una sola entrada de bitácora por reversa (R14).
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

## Lectura con el módulo apagado (IT-260, DEC-212)

Con FIN apagado solo responden `GET /creditos/{terceroId}`, `/por-cobrar`, `/por-cobrar/estado-cuenta/{terceroId}`, `/por-cobrar/{id}`, `/abonos`, `/abonos/{id}`, `/saldos-favor` y, desde IT-362 (DEC-224, H-23 A), `/saldos-iniciales`, `/saldos-iniciales/{id}` y `/saldos-iniciales/plantilla` (permiso `fin.saldo_inicial.cargar`). La carga y las reversas siguen negadas; el detalle puede traer `acciones: ["revertir"]` aunque el `POST` esté negado. Esas rutas llevan `.LecturaHistorica()`; permiso, tipo de PC y aislamiento siguen igual. Una ruta nueva nace negada; la lista está en `docs/borradores/rutas-lectura-modulo-apagado.md`.
