# Dudas que bloquean V1-d (BORRADOR)

Surgen de contrastar SPEC-INV-003 y SPEC-REP-002 (Aprobadas, DEC-239) con `main` (`ccc2ad1c`) y con la
rama abierta de IT-406 (SYN-01). Las técnicas las decide el coordinador; las de negocio llevan
recomendación escrita para Ortega; los valores sin fuente quedan «pendiente de dato». Las DN-I y DN-R de
`dudas-negocio.md` ya están resueltas por DEC-239 y no se repiten.

## Técnicas (para el coordinador)

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| D-T01 | INV-003 §5.3 pide implementar `IAplicadorDeCambioCentral`, que no existe. IT-406 congela `IAplicadorDeEvento` (aplica **en el central**); el lado sucursal del flujo de cambios (§8.8) llega con SYN-06. Además el mismo evento tiene efecto distinto en el central (copia del documento) y en el destino (`inv_traspaso_entrante`, tránsito) | IN1 a IN6 | INV escribe sus casos de uso de aplicación (`AplicarExistenciaRed`, `AplicarSolicitudRed`, `AplicarTraspasoEntrante`, `ReflejarRecepcion`) como servicios propios que reciben el **sobre** (`SobreDeEvento` de IT-406) y prueba con un arnés de dos sucursales que entrega el sobre del origen al destino en proceso. El contrato del lado sucursal lo define el carril S en SYN-06 (SC a SPEC-SYN-002 §7.2; nombre recomendado `IAplicadorDeCambio`, con `Tipos`, `Versiones`, `AplicarAsync(sobre)`); IN6 conecta los servicios a ese contrato. Corrige el nombre en INV-003 §5.3 por SC menor. **Resuelta en SC-035**. |
| D-T02 | El arnés: ¿`EscenarioCentral` de IT-406 o uno propio de INV? | IN1 | Reutilizar `EscenarioCentral` (N sucursales con base propia y reloj controlado) **sin modificarlo**; por eso IN1 abre con IT-406 integrada. Si hace falta algo más, se pide al carril S. **Resuelta en SC-035**. |
| D-T03 | La solicitud es del destino (BR-SYN-005), pero el origen debe listarla como «recibida» y rechazarla sin escribir en un documento ajeno; guardarla en `inv_solicitud_red` con `sucursal_id` de otra sucursal rompe el filtro uniforme por sesión (BR-CORE-002) | IN1 (tabla), IN2 | Copia de solo lectura **en tabla aparte** `inv_solicitud_red_recibida` (como `inv_traspaso_entrante`), con su estado reflejado. El rechazo del origen es su propio hecho (evento `inv.solicitud_red.rechazada`); el destino lo aplica a su original. Tabla adicional a §4: SC menor. **Resuelta en SC-035**. |
| D-T04 | Frecuencia y tamaño de `inv.existencia.publicada` (T5 de la spec) | IN1 | Una tarea periódica por sucursal publica un evento por lote de conceptos cuyo disponible cambió desde el último corte (tope de conceptos por evento según el tope de lote de SYN-02), con `fechaCorte` = momento de la lectura; nunca un evento por movimiento. Intervalo y tope: parámetros **técnicos** que el coordinador fija tras medir con 200,000 conceptos (no son dato del negocio). **Resuelta en SC-035**. |
| D-T05 | `disponible` exacto solo para gerente y almacén (DN-I-07 C), pero `inv.existencia.consultar` lo tienen todos y no hay permiso que los separe | IN1 (un campo) | Hasta que exista el permiso (B-01), **omitir `disponible` para todos** y dar solo `hayExistencia`; la prueba lo afirma. No se usa un permiso ajeno como sustituto. **Resuelta en SC-035** (queda sustituida: con el permiso de B-01, `disponible` va solo a quien lo tenga). |
| D-T06 | Tránsito en el destino: `inv_saldo.en_transito` es por almacén; en un traspaso sin solicitud el origen no conoce los almacenes del destino; y un tránsito sumado por evento sin movimiento lo borraría `inv.saldo.recalcular` (BR-INV-002) | IN3, IN4 | El tránsito del destino es **derivado** de `inv_traspaso_entrante` abiertos (enviado − recibido − dañado). Con solicitud, va al `almacenDestinoId` de la solicitud; sin solicitud, se reporta por sucursal hasta que la recepción elige almacén. `inv.saldo.recalcular` lo recalcula con la misma fórmula. AC-INV-13 se mide por sucursal. **Resuelta en SC-035**. |
| D-T07 | DN-I-10 (los códigos «por revisar» no se traspasan) necesita una marca que aún no existe (alta urgente sin internet, SYN-002 N2) | IN3 | Validarlo cuando exista la marca; mientras, todo concepto de la empresa se traspasa. Anotado en la ficha de IN3; sin código especulativo. **Resuelta en SC-035**. |
| D-T08 | `inv_traspaso.almacen_destino_id NOT NULL` y CHECK `origen <> destino` en `inv/0002` | IN1 | `inv/0006` lo vuelve nulo y reemplaza el CHECK por: (almacén destino y sin sucursal destino, distintos) o (sucursal destino y almacén destino nulo). Ninguna migración integrada se edita |
| R-T01 | REP no puede leer COM, TAL, CRM ni TER (`TablaDeModulos`) | RP1 | RP1 agrega `com`, `tal` y `crm` a las integraciones opcionales de `rep` (matriz de `arquitectura-modular.md`: «REP → Todos, opcional») |
| R-T02 | REP-002 §6.2 pone `IConsultasSeguimiento` en `Terceros.Contratos`, implementado por CRM; los demás módulos publican sus consultas en su propio `*.Contratos` | MQ1, RP4 | `Crm.Contratos/ConsultasParaReportes.cs` (`IConsultasCrm`), igual que los demás; REP → CRM opcional. «Clientes sin compra» lo compone CRM con `IComprasDeTerceros` (V1-c, VS1). SC menor a §6.2 |
| R-T03 | §12 T4: ¿`IConsultasCartera` y `IConsultasPorPagar` una interfaz o dos? | FQ1 | Dos: por cobrar sigue en `IConsultasCartera` (con `AntiguedadAsync`), por pagar en `IConsultasPorPagar`; ambas en `Finanzas.Contratos` |
| R-T04 | §12 T1, T3: `rep_resumen_diario` y REP en modo central | RP5 | Medir primero con 5 sucursales y un año en el central simulado; crear la tabla solo si la consulta directa no cumple. REP corre en `Anfitrion.Central` con el mismo código (DEC-037), después de SYN-04 |
| R-T05 | Indicadores de taller 1, 2, 10 y 12 «ya están en SPEC-REP-001», pero REP no referencia TAL todavía | RP3 | RP3 espera a que E2 los entregue (plan al 19: OC-32); TQ1 los amplía, no los rehace |

## De negocio (recomendación para Ortega)

| Id | Pregunta | Bloquea | Recomendación |
|---|---|---|---|
| B-01 | DN-I-07: ¿qué permiso separa la cantidad exacta de otras sucursales («hay / no hay» para mostrador)? | Solo el campo `disponible` (D-T05) | Permiso nuevo `inv.existencia.consultar_red_cantidad` para Administrador de empresa, Gerente de sucursal y Almacenista; se agrega a `permisos.md` por SC. Sin respuesta, nadie ve la cantidad y nada se detiene. **Resuelta en SC-035** (DEC-243 punto 2). |
| B-02 | DN-R-03 fija roles de `rep.compras.consultar` y `rep.pagar.consultar`, pero no de `rep.crm.consultar` | RP1 (declaración) | Los mismos roles que `crm.actividad.consultar_todas` (`permisos.md` §3.4). **Resuelta en SC-035** (DEC-243 punto 3). |

## Pendiente de dato (sin valor inventado; no bloquea programar)

`inv.red.minutos_atraso` (sin valor: siempre `vigente`, con fecha); tiempo entre cada par de sucursales y
la más cercana (sin dato, el campo se omite); límite de autorización de traspaso por rol (sin límite, todo
traspaso pide autorización); varios almacenes por sucursal en el cliente (fuera del repositorio); rangos de
antigüedad (sin rangos, 422 `rep.antiguedad.sin_rangos`); calendario laboral del taller (sin él, 422
`rep.calendario.no_definido`); tarjetas y umbrales del tablero (sin umbral, sin color);
`rep.consolidado.dias_maximos`.

## Qué bloquea cada iteración

IN1: IT-406 integrada, D-T01, D-T02, D-T03, D-T04, D-T05, D-T08 · IN2: D-T03 · IN3: D-T06, D-T07 ·
IN4: D-T06 · IN6: SYN-03, SYN-06 · CQ1/FQ1: V1-b C4/F4 y R-T03 · RP1: R-T01, B-02 · RP3: R-T05 y E2 ·
MQ1/RP4: R-T02 y V1-c CR3 · RP5: R-T04, SYN-04, IN6.
