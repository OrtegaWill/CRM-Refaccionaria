# Finanzas (FIN)

Crédito a clientes, documentos por cobrar, abonos y saldos a favor (SPEC-FIN-001) y, desde IT-394, documentos por pagar y saldo a favor de proveedor (SPEC-FIN-002, ola V1-b). Sin giro: nada fiscal ni automotriz.

## Rutas (`/api/v1/fin`, 26: 14 de cartera, 4 de por pagar, 4 de pagos a proveedores y 4 de saldo a favor de proveedor)
- `GET/PUT /creditos/{terceroId}`: línea de crédito (permiso `fin.credito.administrar`, idempotente).
- `/saldos-iniciales` (SPEC-FIN-001 §14, permiso `fin.saldo_inicial.cargar`): plantilla, `POST` multiparte (simular y aplicar), lista, detalle paginado y reversa de carga o de partida (motivo `reversaSaldoInicial`, sin semilla, y autorización `fin.saldo_inicial.autorizar_reversa`).
- `GET /por-cobrar`, `/por-cobrar/estado-cuenta/{terceroId}`, `/por-cobrar/{id}`, `/abonos`, `/abonos/{id}`, `/saldos-favor`: consultas con sesión.

## Por pagar (SPEC-FIN-002, IT-394 = F1)
- Rutas (`/api/v1/fin`): `GET /por-pagar` (orden `vence`; filtros `proveedorId`, `estado`, `vencidos`, `venceHasta`, `programadoHasta`), `GET /por-pagar/{id}` (con aplicaciones), `PUT /por-pagar/{id}/programacion` `{ fechaProgramada|null, version }`. Consulta con `fin.cxp.administrar` o `fin.cxp.consultar` (DN-25); programar exige administrar. Todo acotado a la sucursal de la sesión (DN-22). No hay ruta que cree el documento ni escriba saldo.
- Contrato `IPorPagar` (congelado; COM lo llama en su transacción): `RegistrarDocumentoAsync`, `RegistrarSaldoFavorAsync`, `CancelarAsync`, `ConsultarAsync`; idempotentes por origen. Solo MXN. Sin transacción de quien llama lanza `InvalidOperationException`.
- Tablas (`fin/0008`; el 0007 ya era de índices de cartera): `fin_proveedor_candado`, `fin_documento_pagar`, `fin_pago_proveedor_aplicacion` (libro; el pago de F2 no lleva llave foránea al origen), `fin_saldo_favor_proveedor`, `fin_saldo_favor_proveedor_aplicacion`.
- Orden de bloqueos por pagar: 1. `LibroDePorPagar.BloquearProveedorAsync` (un solo `INSERT … ON DUPLICATE KEY UPDATE`), 2. documentos por identificador, 3. saldos a favor por identificador. Programar y cancelar leen primero sin bloquear para conocer al proveedor y luego bloquean en ese orden.
- Trampas: el saldo del documento se recalcula del libro (`LibroDePorPagar.AplicarAsync`/`RecalcularAsync`), la cancelación es una aplicación `cancelacion` por todo el saldo (no cuenta como «vigente» para RP-FIN-05); un saldo a favor cancelado queda con `saldo = 0` y `estado = 'cancelado'` (la verificación diaria de F3 debe esperar 0 en cancelados). Permisos `fin.cxp.autorizar_reversa` y `fin.cxp.consultar` declarados sin roles de semilla distintos del administrador (DN-25: los da el negocio). Rutas nuevas nacen negadas con FIN apagado.
- Eventos: `fin.documento_pagar.registrado|cancelado|programado`, `fin.saldo_favor_proveedor.movido`.

## Pagos a proveedores (SPEC-FIN-002 §5.2, IT-401 = F2)
- Rutas (`/api/v1/fin`, todas con `fin.cxp.administrar`): `POST /pagos-proveedor` (201; idempotente; `pagoId` repetido: 409 `ya_registrado` con el registro), `GET /pagos-proveedor` (`proveedorId`, `desde`, `hasta`, `folio`), `GET /pagos-proveedor/{id}`, `POST /pagos-proveedor/{id}/revertir` `{ operacionId, motivoId, version, autorizacionId? }` (total; sin autorizacion 428; otra persona aprueba; 409 `ya_revertido` con el registro). Todo acotado a la sucursal de la sesion (DN-22). Ninguna ruta acepta `saldo` ni otro campo derivado (422); PUT, PATCH y DELETE: 405.
- Aplicacion: sin `aplicaciones`, a los documentos abiertos de la sucursal del mas antiguo al mas reciente (`vence`, `fecha_documento`, `id`); con ellas, exactamente lo indicado (suma = importe). Mas que lo que se debe: 422 `excede_adeudo` con `adeudo`; sin adeudo: `sin_adeudo`; saldo que bajo: `excede_saldo`. El pago no mueve caja ni banco (DN-18 A).
- Tablas: `fin_pago_proveedor` (`fin/0009`) y el libro `fin_pago_proveedor_aplicacion` (origen `fin.pago_proveedor` + id del pago; la reversa inserta filas `reversa` con `compensa_a_id`; nunca se edita). Serie de folio `fin.pago_proveedor`, letra `L` (prefijo `S1L-`).
- Catalogos sin semilla (los da el negocio, DN-18): forma de pago = motivo de CORE de tipo `formaPagoProveedor`; motivo de reversa = tipo `reversaPagoProveedor`.
- Orden de bloqueos: candado del proveedor, el pago, documentos por identificador (o, en el reparto automatico, por antiguedad, `FOR UPDATE`). La autorizacion de reversa se liga a `fin.cxp.autorizar_reversa`, `fin.pago_proveedor`, el id del pago y su importe; se consume en la misma transaccion.
- Pendiente de dato / decision: roles de `fin.cxp.autorizar_reversa` (DN-25), catalogo de formas de pago y de motivos de reversa, y T5 (hoy se acepta `fechaPago` hasta hoy local, sin tope hacia atras).
- Eventos: `fin.pago_proveedor.registrado|revertido`. Pruebas: `PagosProveedorPruebas` (las carreras retienen `fin_proveedor_candado` con otra conexion: quitar el candado hace fallar la espera).

## Saldo a favor de proveedor y estado de cuenta (SPEC-FIN-002 §5.2, IT-407 = F3)
- Rutas (`/api/v1/fin`): `GET /saldos-favor-proveedor` (`proveedorId`, `conSaldo`), `GET /saldos-favor-proveedor/{id}` (con sus aplicaciones y reversas: de ahí sale el id que pide la reversa), `POST /saldos-favor-proveedor/aplicar` `{ operacionId, saldoFavorId, documentoPorPagarId, importe }` (201) y `POST /saldos-favor-proveedor/aplicaciones/{id}/revertir` `{ operacionId, motivoId, autorizacionId? }` (total; 428 sin autorización; otra persona; sin `version`: la aplicación es inmutable), `GET /por-pagar/estado-cuenta/{proveedorId}?desde&hasta`. Lecturas con `fin.cxp.administrar` o `fin.cxp.consultar`; aplicar y revertir exigen administrar. Todo acotado a la sucursal de la sesión; con FIN apagado, negadas.
- Reglas: se aplica a un documento abierto del mismo proveedor y sucursal; `importe ≤ saldo` del saldo a favor (`fin.saldo_favor_proveedor.insuficiente`) y del documento (`fin.por_pagar.excede_saldo`); referencia ajena o inexistente: 422 `fin.saldo_favor_proveedor.no_coincide`; misma `operacionId`: 409 `ya_registrado` (o `ya_revertido`) con el registro. La reversa compensa la fila del saldo a favor (`compensa_a_id`) y la fila `saldoFavor` del libro del documento con una `reversa`. Motivo del tipo `reversaPagoProveedor` (sin semilla). Autorización ligada a `fin.cxp.autorizar_reversa`, `fin.saldo_favor_proveedor_aplicacion`, el id de la aplicación y su importe.
- Libro del documento: origen `fin.saldo_favor_proveedor_aplicacion` + id de la fila de `fin_saldo_favor_proveedor_aplicacion` (la fila de aplicación o la de reversa). Tabla (`fin/0010`): `motivo_id`, `autorizacion_id` y `operacion_id` único por empresa.
- Orden de bloqueos: candado del proveedor, documento, saldo a favor (como F1 y F2). El saldo del saldo a favor se recalcula de su libro (`importe − Σ`, la reversa resta); solo lo escribe `SaldosFavorProveedor`.
- Estado de cuenta: SQL con `UNION` de documentos (cargo) y libro (abono; la reversa es cargo); la fecha es `creado_en`; `desde` incluido, `hasta` excluido; saldo inicial por SQL. `saldosFavor.saldo` es el disponible (vigente).
- Verificación diaria (`CompararPorPagarAsync` en `Tareas.cs`, también en `verificar-datos`): saldo de documento contra libro, estado contra libro, saldo a favor contra sus aplicaciones (cancelado = 0), aplicación sin fila en el libro del documento y fila del libro sin aplicación. Solo lee.
- Proceso abierto (T7): documentos por pagar abiertos con saldo y saldos a favor de proveedor con saldo impiden deshabilitar FIN.
- Pendiente de dato: roles de `fin.cxp.autorizar_reversa` y `fin.cxp.consultar` (DN-25) y los motivos de reversa. El «Dado» de AC-V1B-17 falta en `criterios-aceptacion.md` (se interpretó con el flujo de AC-V1B-16).

## Descuento por liquidación (SPEC-FIN-001 §15, DEC-339, IT-1245)
- Entra por el abono de caja: `RegistrarAbonoComando.Descuento` (`tipo` `porcentaje` o `monto`, `valor`) y `AutorizacionId`. Solo al liquidar por completo los documentos incluidos; se cobra `C` = saldo total − descuento y `fin_abono.importe` es solo `C`.
- Cálculo y reparto puros en `ReglasDeFinanzas` (`CalcularDescuento`, `RepartirDescuento`): sobre el total, mitad hacia arriba; los centavos sobrantes, al documento más antiguo que los admita.
- Libro: fila `descuento` por documento, con origen el abono; resta igual que `abono`. Columnas `descuento_*` en `fin_abono` (`fin/0011`).
- Autorización `fin.abono.autorizar_descuento` siempre y sin límite, ligada a una huella (abono, cliente, tipo, valor, descuento, saldo total y cada documento con su saldo). Lo que impide el descuento se revisa antes de pedirla. El motivo queda en la autorización; la bitácora (`fin_abono` / `descuento`) lleva su identificador y quién autorizó.
- La reversa del abono revierte también sus filas `descuento`; por caja sale solo `C`. La cancelación de la venta las revierte sin pasarlas a saldo a favor, y la devolución solo convierte lo abonado en dinero (422 `fin.abono.descuento_no_convertible`).
- Trampa: al sumar filas «del abono» decide si quieres dinero (`abono`) o saldo (`abono` y `descuento`). Sin efecto fiscal ni en el corte. Pruebas: `DescuentoPorLiquidacionPruebas` y `DescuentoPorLiquidacionReglasPruebas`.

## Contratos
- Ofrece (`Finanzas.Contratos`): `ICredito` (validar y crear documento, folio, saldo, devolución, declarar abonos pasados a saldo a favor, cancelación), `ISaldosFavor` (registrar, aplicar, revertir, consultar), `IAbonos` (registrar, revertir). Se llaman dentro de la transacción de VEN o POS.
- Ofrece a REP (`ConsultasParaReportes.cs`): `IConsultasCartera` (cartera por cobrar) e `IConsultasPorPagar` (IT-467: `PorPagarAsync` por proveedor con saldo a favor aparte; `AntiguedadAsync(alcance, corte, rangos, "pagar"|"cobrar")`). Alcance (empresa y sucursales) como dato, nunca de la sesión; sin rangos (lista vacía) todo lo vencido sale en `FueraDeRango`; rangos traslapados o tipo desconocido lanzan `ArgumentException`. `corte` fija los días de vencido y deja fuera lo emitido después; el saldo es el vigente, no una reconstrucción histórica.
- Usa: TER (`ITerceros`), CORE (parámetros, autorizaciones, motivos, folios, bitácora, eventos).
- Eventos: línea actualizada, crédito bloqueado, documento por cobrar registrado (versión 2: `origenTipo` y `referenciaAnterior`), saldo inicial aplicado y revertido, aplicación registrada, abono revertido, saldo a favor movido.

## Tablas
`fin_cliente_candado`, `fin_linea_credito`, `fin_documento_cobrar`, `fin_abono`, `fin_abono_aplicacion` (libro), `fin_saldo_favor`, `fin_saldo_favor_aplicacion`, `fin_verificacion`, `fin_saldo_inicial_carga`, `fin_saldo_inicial_partida`, `fin_saldo_inicial_reversa_operacion`, `fin_devolucion_de_abono`, y las de por pagar y pagos (`fin_proveedor_candado`, `fin_documento_pagar`, `fin_pago_proveedor`, `fin_pago_proveedor_aplicacion`, `fin_saldo_favor_proveedor`, `fin_saldo_favor_proveedor_aplicacion`). Migraciones `fin/0001` a `fin/0011` (la 0007 solo agrega índices; la 0008 es de por pagar; la 0009, de pagos a proveedores; la 0010, de la reversa de la aplicación de saldo a favor de proveedor; la 0011, del descuento por liquidación) (declaradas con huella en `Pruebas/Arquitectura/Cuentas/CuentasDeFinanzas.cs`).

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

## En el central (IT-658, SPEC-SYN-002 §7.3 y §8.3; `Finanzas.Aplicacion/Sincronizacion`)
- Publicar: `FinanzasModulo` arma `RegistroDeCambios` con `EventosConFilasDeFinanzas`, que agrega a cada evento de `TablasDeFinanzasReplicadas.TiposConFilas` el campo opcional `filas` (tabla → filas completas tal como quedaron en la transacción, columnas con su nombre de base, sin `empresa_id`), sin subir la versión. Qué filas: las que nombra el cuerpo (`Directas`) más el documento y el saldo a favor de cada fila del libro. Los de saldos iniciales (`aplicado`, `revertido`) no llevan filas.
- No viajan: candados, carga y partidas de saldos iniciales y su operación de reversa, `fin_devolucion_de_abono` y `fin_verificacion`.
- Aplicar (`AplicadorDeFinanzas`, registrado por `FinanzasModulo.RegistrarParaElCentral`, que llama `AnfitrionCentral`): copia sin recalcular. Primero revisa todo y después escribe. Fila del libro (sin `version`): se inserta una vez. Con `version`: se escribe si la del evento es ≥ la guardada. Fila con `sucursal_id` distinto del sobre, o ya guardada de otra empresa o sucursal: `OtraEmpresa`. Referencia de FIN (documento, saldo a favor, fila compensada) que no está: `Falta` (`fin.documento_cobrar`, …); de otra empresa: `OtraEmpresa`. El tercero no se lee (frontera con TER): si falta, su llave foránea da `Falta(ter.tercero)`; uno de otra empresa no se distingue (como en VEN y POS). Usuario que falta (llave foránea): `Falta(fin.referencia)`. Folio repetido: `Error` (revisión).
- Línea de crédito: si la empresa ya tiene una para el cliente con otro id (la de otra sucursal), se conserva la del central y la del evento no se escribe (§5; `uq_fin_linea_credito_empresa_id_tercero_id`).
- Evento sin `filas` (anterior a IT-658): solo comprueba que lo que nombra ya esté (lo trae la línea base, D1); si no, `Falta`.
- Claves: `terceroId`/`proveedorId` del cuerpo y los documentos de las filas; los de saldos iniciales, la carga.
- Trampa: un abono de una sucursal sobre un documento de otra (posible solo con base compartida) va a revisión, porque la fila del documento es de otra sucursal.
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/AplicacionDeFinanzasPruebas` (ordenan la bandeja por sucursal y secuencia: la secuencia es por sucursal).

## Línea base y conciliación (IT-660, SPEC-SYN-002 §7.2, §8.6 y §8.10; `Sincronizacion/LineaBaseDeFinanzas.cs`)
- `ExportadorDeLineaBaseDeFinanzas` (módulo `fin`), registrado en `RegistrarParaElCentral` (sucursal y central). Mismas tablas y columnas que los eventos (`TablasDeFinanzasReplicadas.Todas`, en su orden) más `empresa_id`: no viajan candados, carga/partidas/reversa de saldos iniciales, `fin_devolucion_de_abono` ni `fin_verificacion`. En las tablas del libro (`compensa_a_id`), las filas que compensan van en bloques posteriores.
- Alcance: tablas con `sucursal_id`, por empresa y sucursal; línea de crédito, saldo a favor de cliente y sus aplicaciones, por empresa (D3: viajan con cada sucursal que adopta); aplicaciones de saldo a favor de proveedor, por la sucursal de su saldo a favor.
- Carga: solo inserta lo que falta (por id; la línea, también por cliente: si el central ya tiene una con otro id, se conserva la suya, como el aplicador). Fila, id o padre de otra empresa o sucursal, o padre no cargado: lanza `fin.linea_base.rechazada` y SYN revierte.
- Totales del día (fecha de alta, día local): `documentosPorCobrar`, `documentosPorPagar`, `abonos` (sin forma: la tiene CAJA), `pagosProveedor` y `pagosProveedor.<formaId>`, cada uno con su `importe…`. Del historial, además `filas.`, `importe.` y `saldo.` por tabla (la línea, sin sumar el límite).
- Trampa: las filas de la empresa se cuentan solo las de esta línea base (las exportadas, o las cargadas o presentes), en la misma instancia del exportador: el central guarda las de todas las sucursales. Un exportador nuevo sin exportar ni cargar las da en cero.
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/LineaBaseDeFinanzasPruebas` (la misma base hace de sucursal y de central; dos sucursales cargan).

## Verificación tras migrar o restaurar (IT-127)

El comando `verificar-datos` pide a este módulo, por `IVerificacionDeDatos` (solo lectura): saldos contra su libro, huérfanas entre tablas `fin_` y folios de abono. Una tabla o relación nueva se agrega a su lista.

## Procesos abiertos para deshabilitar FIN (IT-224)

`ProcesosAbiertos.cs` implementa `IProcesosAbiertos`: documentos por cobrar no cancelados con saldo y saldos a favor con saldo, de todas las sucursales de la empresa.

## Lectura con el módulo apagado (IT-260, DEC-212)

Con FIN apagado solo responden `GET /creditos/{terceroId}`, `/por-cobrar`, `/por-cobrar/estado-cuenta/{terceroId}`, `/por-cobrar/{id}`, `/abonos`, `/abonos/{id}`, `/saldos-favor` y, desde IT-362 (DEC-224, H-23 A), `/saldos-iniciales`, `/saldos-iniciales/{id}` y `/saldos-iniciales/plantilla` (permiso `fin.saldo_inicial.cargar`). La carga y las reversas siguen negadas; el detalle puede traer `acciones: ["revertir"]` aunque el `POST` esté negado. Esas rutas llevan `.LecturaHistorica()`; permiso, tipo de PC y aislamiento siguen igual. Una ruta nueva nace negada; la lista está en `docs/borradores/rutas-lectura-modulo-apagado.md`.
