# CRM (seguimiento y oportunidades) — resumen

SPEC-CRM-001 §6.1 (DEC-165) y SPEC-CRM-002 §4 a §9 (CR1, IT-417: etapas y oportunidades; CR2, IT-425: prospectos; CR3, IT-435: embudo e indicadores; CR4, IT-437: segmentos; CR4b, IT-441: recorridos por llave y tope). Depende solo de TER. Servidor: `Crm.Api`, `Crm.Aplicacion` (SQL directo), `Crm.Dominio`, `Crm.Contratos`. Partes 1 y 2 hechas (IT-060): interacciones, tareas, seguimiento de cotizaciones e indicadores.

## Rutas (`/api/v1/crm`, todas `Cache-Control: no-store`)
`POST|GET /interacciones`, `GET /interacciones/{id}`; `POST|GET /tareas`, `GET|PUT /tareas/{id}`, `POST /tareas/{id}/reasignar|cerrar`; `GET /responsables`; `GET /pendientes`; `GET /seguimiento` (sesión) y `GET /indicadores` (`crm.actividad.consultar_todas`, `desde` y `hasta` AAAA-MM-DD, hasta 366 días). `GET|POST /etapas`, `PUT /etapas/{id}`; `POST|GET /oportunidades`, `GET|PUT /oportunidades/{id}`, `POST /oportunidades/{id}/avanzar|ganar|perder` (IT-417). `POST|GET /prospectos`, `GET|PUT /prospectos/{id}`, `POST /prospectos/{id}/convertir` (IT-425). `POST|GET /segmentos`, `GET|PUT /segmentos/{id}`, `GET /segmentos/{id}/terceros` (IT-437). Sin DELETE. Lecturas con `.ConSesion()` y uno de los dos permisos (lo comprueba el caso de uso).

## Contratos
Usa: `IAvisos` (CORE, recordatorios), `IRolesDeTercero` (nuevo, TER: alta de prospecto, rol `cliente`, roles), `ITerceros`, `IContactos` (nuevo, TER), `IUsuarios`, `IUsuariosConPermiso` y `IModulosDeEmpresa` (nuevos, CORE), `IParametros`, `IZonaDeLaSucursal`, `IBitacora`, `IEventos`. Ofrece `ISeccionHistorialTercero` («Seguimiento»; solo la empresa y la sucursal de la sesión, DEC-209; la sección «Crédito» de FIN es de empresa). Consume `IDocumentosPorSeguir` (TER; lo implementan VEN con `DocumentosPorSeguirDeCotizaciones` y TAL con presupuestos y recomendaciones; «por vencer» es todo lo vigente dentro del plazo salvo `vencida`, `convertida`, `perdida` o `rechazada`): una fuente sirve si su módulo está habilitado y el usuario tiene `PermisoRequerido`; `SoloResponsableId` es nulo solo con `crm.actividad.consultar_todas` y el `PermisoVerTodos` de la fuente. `relacionado` se valida contra la fuente (mismo 422 para tipo, visibilidad o tercero malos).

## Tablas (`database/migrations/crm/0001` a `0006`)
`crm_interaccion` (Leer, Insertar), `crm_tarea`, `crm_etapa` y `crm_oportunidad` (Leer, Insertar, Actualizar) `crm_prospecto_dato` y `crm_segmento` (Leer, Insertar, Actualizar) y `crm_oportunidad_historial` (Leer, Insertar). Parámetros `crm.recordatorio_dias`, `crm.seguimiento_vencidas_dias`, `crm.tarea_automatica_por_vencer`.

## Tarea programada `crm.tareas.revisar`
`TareaDeRecordatoriosDeCrm` (`Plataforma:Crm:TareasProgramadas=false` la apaga). Paso 1: `crm.tarea.vencida` una vez por tarea y fecha, sin subir `version`. Paso 2 (solo con `crm.tarea_automatica_por_vencer`, que nace apagado): tarea automática por documento por vencer sin interacción ni tarea abierta, solo de las fuentes con `CreaTareaPorVencer` (las de taller no: SPEC-TAL-005 P3); `origen_clave` única. Paso 3 (siempre): cierra la automática si el documento quedó `convertida`/`autorizada` o `perdida`/`rechazada`; si venció, sigue abierta. Paso 4: recordatorios por la bandeja (abajo).

## Recordatorios por la bandeja (IT-502, SPEC-CRM-002 §6 punto 7, AC-CRM-08)
- Tipos (`AvisosDeCrm`): `crm.tarea.por_vencer|vencida` y `crm.oportunidad.por_vencer|vencida`; enlace `crm.tarea` o `crm.oportunidad` con su id; destino, el responsable. Sin asunto, título ni monto en el texto.
- Por vencer: abierta con fecha de hoy a hoy + `crm.recordatorio_dias`. Vencida: fecha anterior a hoy. Clave única `tipo:id:fecha`: reasignar no vuelve a avisar la misma fecha; volver a una fecha ya avisada tampoco.
- El aviso de tarea vencida va en la transacción que marca `vencida_avisada_para` y publica `crm.tarea.vencida`: o todo o nada. Las vencidas marcadas antes de IT-502 no reciben aviso.
- «Una sola vez» no depende de `core_aviso` (que se purga): cada fila guarda la fecha avisada en `por_vencer_avisada_para` o `vencida_avisada_para` (tarea y oportunidad; migración 0006), en la transacción del aviso y sin subir `version`. Las ya marcadas no se leen ni se bloquean.

## Etapas y oportunidades (IT-417)
- Permisos: `crm.oportunidad.administrar` (escribir; leer también con `consultar_todas`) y `crm.etapa.administrar` (solo Administrador de empresa; las etapas son de empresa). Motivo de pérdida: tipo `crm.oportunidad.perdida` (`TiposDeMotivoDeCrm`); `motivo_cierre_id` es opaco (sin FK a CORE, modelo-logico §8) y se valida con `IMotivos`.
- Visibilidad: `responsable_id` = usuario de la sesión; con `consultar_todas`, toda la sucursal. Se filtra en el SQL (`CargarAsync`): lo ajeno es 404 y ni se bloquea.
- Estado: `abierta` → `ganada` | `perdida`, definitivo. La etapa destino de ganar y perder es la primera activa de ese tipo (por `orden`, `id`); sin ella, 422 `core.datos_invalidos` (campo `etapa`). La probabilidad al mover es la del cuerpo (solo en avanzar) o la `probabilidad_base` de la etapa destino.
- Historial: avanzar, ganar y perder insertan una fila con `version_resultante` (la versión que toma la oportunidad: da el orden sin `MAX + 1`).
- Eventos: `crm.oportunidad.creada|actualizada|avanzada|ganada|perdida` con la foto completa de la fila (incluye `titulo`) y `versionAnterior`. La bitácora no lleva el texto del título.
- Datos del negocio (etapas, `probabilidad_base`, motivos, monedas): nada se siembra; pendiente de dato.

## Prospectos (IT-425)
- Un prospecto es un tercero con el rol `prospecto` (TER); `crm_prospecto_dato` (PK `tercero_id`) guarda origen, interés, calificación (texto libre; lista de orígenes pendiente de dato), `sucursal_id` de registro y `convertido_en`. La ruta usa el id del tercero.
- Alta (`AdministrarProspectos.CrearAsync`): `RegistrarProspectoAsync` y la fila, una transacción. «Duplicado» (mismo teléfono, BR-TER-001) → 409 `crm.prospecto.posible_duplicado` con `existente`; no se crea nada. Duplicado por RFC no aplica al alta mínima.
- Convertir: `FOR UPDATE` de la fila, `AgregarRolAsync(cliente)`, `convertido_en`; el rol `prospecto` se conserva. Ya convertido o con rol `cliente` → 422 `crm.prospecto.ya_es_cliente`.
- Visibilidad (T-09, en el SQL): registrados por el usuario en la sucursal, o con oportunidad o tarea a su cargo en ella; con `consultar_todas`, registrados en la sucursal o con oportunidad o tarea en ella. Ajeno: 404.
- Eventos `crm.prospecto.registrado|actualizado|convertido` con la foto completa. La bitácora no lleva el texto de `interes`. Rutas negadas con CRM apagado.

## Embudo e indicadores (IT-435)
- `GET /embudo` (sesión; `crm.oportunidad.administrar` o `consultar_todas`, lo comprueba el caso de uso; 403 sin ellos; negada con CRM apagado). Por etapa de tipo abierta (activas, y desactivadas que aún tienen abiertas) y por moneda: `oportunidades`, `montoEstimado` y `ponderado` (Σ monto × probabilidad ÷ 100, exacto, sin redondear: redondeo pendiente de dato) más `rotuloDelPonderado`. Nunca suma monedas; solo `estado = 'abierta'`. Empresa y sucursal de la sesión; sin `consultar_todas`, solo las del responsable (en el SQL, `ConsultasDeEmbudo`).
- `GET /indicadores` añade `oportunidadesPorEtapa` (conteo de abiertas de la sucursal) y `clientesSinCompra`, que solo se calcula si llega `diasSinCompra` (N, sin valor por omisión; 0 o mayor que el día número del calendario: 422; ilegible o negativo: 400) y hay un `IComprasDeTerceros` de un módulo habilitado (si no, `null`). Pagina con `pagina` y `tamano`.
- Clientes sin compra: recorre `ICriteriosDeSegmento` (TER, rol `cliente`, de 200 en 200) y pide `UltimasComprasAsync` (alcance = empresa y sucursal de la sesión). Sin compra = nunca compró o su última fue hace N días o más. No usa `SinCompraAsync` (no conoce roles). Por llave desde IT-441 (ver «Segmentos»), con el mismo tope y el mismo 422.
- Pendiente de dato: redondeo del ponderado; si `oportunidadesPorEtapa` debe incluir cerradas del periodo.

## Segmentos (IT-437)
- `crm_segmento` (de empresa): `nombre` único por empresa y `criterios` JSON. Permiso `crm.oportunidad.administrar` en las cinco rutas (403 sin él); negadas con CRM apagado. Alta y cambio: bitácora (valor anterior y nuevo de nombre y criterios), evento `crm.segmento.guardado` con la foto completa, `PUT` con `FOR UPDATE` y `version` (409 `core.version_obsoleta`); nombre repetido: 422 `core.datos_invalidos`.
- Criterios, esquema `version: 1` (`ReglasDeSegmentos`): `clasificaciones` (ids), `roles` (`cliente`, `proveedor`, `prospecto`), `conUnidades` (bool) y `compras` (`desde`, `hasta`: al menos una compra en ese periodo). Otra clave (por ejemplo `zona`, TER no la define: pendiente de dato), otra versión o un tipo malo: 422 `crm.segmento.criterio_no_valido` con el campo. Se guarda la forma canónica (claves y listas ordenadas), nunca el texto recibido. Un segmento solo con `version` devuelve todos los terceros activos (pendiente de dato si negocio no lo quiere).
- `GET /segmentos/{id}/terceros` calcula al consultar, paginado (`pagina`, `tamano` hasta 200) con `datos`, `total`. Sin criterio de compras ni N se pagina directo en `ICriteriosDeSegmento` (TER: solo la empresa de la sesión, activos, sin el «público en general»: el cliente genérico de mostrador no sale). Con `compras` o `diasSinCompra` recorre TER de 200 en 200 y pide a `IComprasDeTerceros` (alcance: empresa y sucursal de la sesión): costo O(terceros del segmento), con `UltimaCompra` en cada elemento si hay N.
- `diasSinCompra` (N): opcional, sin valor por omisión; 0, mayor que el día número del calendario o segmento sin rol `cliente`: 422; ilegible: 400. Sin compra = nunca compró o la última fue hace N días o más. Sin módulo de compras habilitado y con `compras` o N: 422 `core.datos_invalidos` (campo `compras`; código propio pendiente de dato).
- Recorridos por llave (IT-441, CR4b): con `compras` o `diasSinCompra` (y `clientesSinCompra` de `/indicadores`) `RecorridoDeTerceros` lee TER con `ListarDespuesDeAsync` (lotes de 200 por id, sin conteo ni desplazamiento: costo lineal; antes 48 s con 50,000 clientes por el `OFFSET`), evalúa compras por lote y **ordena en memoria por nombre (sin mayúsculas ni acentos) e id**: el orden que ve la persona es el de siempre, no el de la llave. Guarda en memoria id, nombre y última compra de los que cumplen (a lo más el tope). Tope `LimitesDeRecorrido.MaximoDeTerceros` = 100,000 terceros **leídos** (meta de la especificación; valor del negocio pendiente de dato; singleton que las pruebas sustituyen): pasado el tope, 422 `crm.segmento.demasiado_grande` con `maximo`, sin resultado parcial. La página directa (sin compras ni N) no se topa. Volumen (CP-CRM-441-3, siempre corre): 20,000 clientes con N, aserción generosa de 30 s.
- Volumen anterior (`PLATAFORMA_VOLUMEN_SEGMENTOS=1`, `SegmentosPruebas`, fuera de la CI; hoy la ruta con compras ya no es la medida de entonces): página directa 133 ms con 20,000 y 223 ms con 50,000 clientes.

## Orden de bloqueos
Recordatorios: `FOR UPDATE` de la sola fila (tarea u oportunidad), la inserción del aviso en CORE y la marca en la misma fila.
Prospecto: `FOR UPDATE` de la fila de `crm_prospecto_dato` y luego, por contrato, la ficha del tercero en TER (nunca al revés). Segmento: `FOR UPDATE` de la fila (cambiar) y nada más. Oportunidad: `FOR UPDATE` de la oportunidad (id, empresa, sucursal, responsable si no ve todas) y luego `FOR SHARE` de la etapa destino (crear, avanzar, ganar, perder). Cambiar una etapa: `FOR UPDATE` de la etapa y después cuenta las abiertas (`crm.etapa.en_uso`): quien crea o avanza a ella espera, y al confirmar la cuenta lo incluye. Nunca se toma la oportunidad después de la etapa.

Corregir, reasignar y cerrar: `SELECT … FOR UPDATE` de la tarea (id, empresa, sucursal); una sola fila.

## Trampas
- 0002 (IT-318): el historial usa `ix_crm_interaccion_tercero_sucursal` e `ix_crm_tarea_tercero`, ambos con `sucursal_id` tras `tercero_id`; sin eso el conteo leía la sucursal entera (500,000 filas). `ix_crm_interaccion_tercero` (sin sucursal) no se quita: la lista de interacciones del tercero toma de él el orden por `momento`.
- «Vencida/hoy» salen del día local de la sucursal, no del UTC.
- Ni bitácora ni registro llevan el texto de `resumen`, `asunto` ni `resultado`.
- Las pruebas que adelantan el reloj necesitan `VidaAccesoMinutos` y `VidaRenovacionMinutos` grandes.
- Una oportunidad con `relacionado` valida contra `IDocumentosPorSeguir` (mismo 422 que las tareas); solo una ganada lo lleva (CHECK).
- La barrera de las pruebas de carrera: una conexión retiene la fila con `FOR UPDATE` hasta que `INNODB_TRX` muestra las peticiones en LOCK WAIT de esa base.
- Cierres de VEN sin función sobre la columna: convertida por `actualizado_en` en [Inicio, FinExcluido); vencida por `vigente_hasta` entre Desde-1 y Hasta-1; perdida = menor entre día de `actualizado_en` y `vigente_hasta`+1. No hay índice sobre `actualizado_en`: si el volumen lo pide, migración `ven/` nueva (fuera de la reserva).
- Prueba de volumen: `PLATAFORMA_VOLUMEN_CRM=1` (no corre en la CI).
- `sinResponsable=true` solo con `estado=abierta` (422 `core.datos_invalidos`, IT-310, H-7). La pantalla `P/crm/tareas.ts` aún permite marcarlo en «Cerradas»: pendiente, fuera de la reserva de IT-310.

## Lectura con el módulo apagado (IT-260, DEC-212)

Con CRM apagado solo responden `GET /interacciones`, `/interacciones/{id}`, `/tareas`, `/tareas/{id}`, `/seguimiento`, `/oportunidades` y `/oportunidades/{id}`; `GET /etapas` y todas las escrituras quedan negadas. `/responsables`, `/pendientes` e `/indicadores` quedan negadas. Esas rutas llevan `.LecturaHistorica()`; permiso, tipo de PC y aislamiento siguen igual. Una ruta nueva nace negada; la lista está en `docs/borradores/rutas-lectura-modulo-apagado.md`.

## En el central (IT-753)

`AplicadorDeCrm` (`Crm.Aplicacion/Sincronizacion`) copia en el central lo que la sucursal publica en `crm.*` (SPEC-SYN-002 7.3 y 8.3). Cada evento lleva el campo opcional `filas` (misma version 1 del evento): las filas que cambiaron, leidas en la misma transaccion (`TablasDeCrmReplicadas`, `RegistroDeCrm.EventoAsync`). El central las copia sin recalcular; corre en la transaccion de SYN, no publica ni escribe bitacora, y no toca tablas de otros modulos. Se registra tambien en la sucursal (`CrmModulo.RegistrarParaElCentral`), como TAL.

- **D1.** `crm_etapa` no tiene evento propio: viaja en `filas` de cada evento de oportunidad (la que cita; en avanzada, ganada y perdida, todas las del historial). Gana la version mayor.
- **D2.** Nombre repetido de la empresa con otro id (etapa 80, segmento 120): el central guarda la fila con su id y `nombre~<ultimos 12 digitos del id>`, recortando el nombre; se recalcula igual en cada evento.
- **D3.** Una fila se reescribe si su `version` es mayor **o igual** que la guardada; menor, no toca. `crm.tarea.vencida` no sube la version, por eso el igual.
- **D4.** Claves: la raiz (`crm.interaccion`, `crm.tarea`, `crm.oportunidad`, `crm.prospecto` con el id del tercero, `crm.segmento`) y `crm.etapa` de cada etapa citada. Nunca `ter.tercero`. Cuerpo ilegible: lista vacia.
- **D5.** Fila de sucursal con `sucursal_id` distinto al del sobre, o fila guardada de otra empresa o sucursal: `OtraEmpresa`. Llave foranea que falla (tercero o usuario que aun no llega): `Falta`. Llave unica repetida fuera de D2: `Error`. Interaccion e historial de etapas: solo insercion.
- **D6.** Evento sin `filas` (anterior a IT-753): `Aplicado` si su raiz ya esta en el central con la misma empresa y sucursal; si no, `Falta`. Lo anterior lo traera la linea base de CRM (iteracion siguiente).
- **D7.** `resumen`, `asunto`, `resultado`, `interes` y `criterios` viajan en `filas`, pero nunca en un resultado de error, un registro tecnico ni una excepcion.
- `crm.tarea.por_vencer`, `crm.oportunidad.por_vencer`, `crm.oportunidad.vencida` y los avisos son de la bandeja de CORE y no se aplican. Los roles del tercero que cambia `prospecto.convertido` los publica TER.

## Linea base y conciliacion (IT-783)

`ExportadorDeLineaBaseDeCrm` (`Crm.Aplicacion/Sincronizacion/LineaBaseDeCrm.cs`, `IExportadorDeLineaBase`, modulo `crm`) sube el CRM completo de una sucursal cuando adopta el central (SPEC-SYN-002 7.2, 8.6 y 8.10). Imita la linea base de Taller; se registra en `CrmModulo.RegistrarParaElCentral`, asi que queda en la sucursal y en el central.

- **D1.** Toda la historia: oportunidades con su historial, interacciones y tareas, de solo insercion, se cargan todas.
- **D2.** Las mismas 7 tablas y columnas que los eventos (`TablasDeCrmReplicadas.Todas`, en ese orden) mas `empresa_id`; bloques de 500 filas, formato 1.
- **D3.** Etapas y segmentos son de la empresa y viajan con la sucursal que adopta. Un nombre que la empresa ya tiene con otro id entra con el sufijo `nombre~<ultimos 12 digitos del id>` (`TablasDeCrmReplicadas.NombreConSufijo`, el mismo de los eventos). La misma fila (mismo id) no se toca y cuenta como de esta linea base; en los totales solo se cuentan las de esta linea base.
- **D4.** `crm_prospecto_dato` se identifica por `tercero_id`; si ya existe de otra empresa o sucursal, el bloque se rechaza.
- **D5.** Rechazo completo (SYN revierte): fila de otra empresa o sucursal, identificador ya de otra empresa o sucursal, referencia a una etapa u oportunidad que no esta cargada, modulo distinto de `crm` o formato desconocido. El texto del rechazo nunca lleva resumen, asunto, resultado, interes ni criterios.
- **D6.** Totales: `filas.<tabla>` (7), `oportunidades` y `oportunidades.<estado>`, `tareas` y `tareas.<estado>`, `interacciones`. El rango usa `creado_en` por el dia local de la sucursal; sin monto.
- **D7.** Modulo `crm`. **D8.** Solo sube: no se baja CRM a otras sucursales ni se reenvia la de las ya enlazadas.