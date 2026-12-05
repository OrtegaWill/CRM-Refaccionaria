# CRM (seguimiento) — resumen

SPEC-CRM-001 §6.1 (DEC-165). Depende solo de TER. Servidor: `Crm.Api`, `Crm.Aplicacion` (SQL directo), `Crm.Dominio`, `Crm.Contratos`. Partes 1 y 2 hechas (IT-060): interacciones, tareas, seguimiento de cotizaciones e indicadores.

## Rutas (`/api/v1/crm`, todas `Cache-Control: no-store`)
`POST|GET /interacciones`, `GET /interacciones/{id}`; `POST|GET /tareas`, `GET|PUT /tareas/{id}`, `POST /tareas/{id}/reasignar|cerrar`; `GET /responsables`; `GET /pendientes`; `GET /seguimiento` (sesión) y `GET /indicadores` (`crm.actividad.consultar_todas`, `desde` y `hasta` AAAA-MM-DD, hasta 366 días). Sin DELETE. Lecturas con `.ConSesion()` y uno de los dos permisos (lo comprueba el caso de uso).

## Contratos
Usa: `ITerceros`, `IContactos` (nuevo, TER), `IUsuarios`, `IUsuariosConPermiso` y `IModulosDeEmpresa` (nuevos, CORE), `IParametros`, `IZonaDeLaSucursal`, `IBitacora`, `IEventos`. Ofrece `ISeccionHistorialTercero` («Seguimiento»; solo la empresa y la sucursal de la sesión, DEC-209; la sección «Crédito» de FIN es de empresa). Consume `IDocumentosPorSeguir` (TER; lo implementa VEN con `DocumentosPorSeguirDeCotizaciones`): una fuente sirve si su módulo está habilitado y el usuario tiene `PermisoRequerido`; `SoloResponsableId` es nulo solo con `crm.actividad.consultar_todas` y el `PermisoVerTodos` de la fuente. `relacionado` se valida contra la fuente (mismo 422 para tipo, visibilidad o tercero malos).

## Tablas (`database/migrations/crm/0001` y `0002`)
`crm_interaccion` (Leer, Insertar) y `crm_tarea` (Leer, Insertar, Actualizar). Parámetros `crm.recordatorio_dias`, `crm.seguimiento_vencidas_dias`, `crm.tarea_automatica_por_vencer`.

## Tarea programada `crm.tareas.revisar`
`TareaDeRecordatoriosDeCrm` (`Plataforma:Crm:TareasProgramadas=false` la apaga). Paso 1: `crm.tarea.vencida` una vez por tarea y fecha, sin subir `version`. Paso 2 (solo con `crm.tarea_automatica_por_vencer`, que nace apagado): tarea automática por cotización por vencer sin interacción ni tarea abierta; `origen_clave` única. Paso 3 (siempre): cierra la automática si el documento quedó `convertida` o `perdida`; si venció, sigue abierta.

## Orden de bloqueos
Corregir, reasignar y cerrar: `SELECT … FOR UPDATE` de la tarea (id, empresa, sucursal); una sola fila.

## Trampas
- 0002 (IT-318): el historial usa `ix_crm_interaccion_tercero_sucursal` e `ix_crm_tarea_tercero`, ambos con `sucursal_id` tras `tercero_id`; sin eso el conteo leía la sucursal entera (500,000 filas). `ix_crm_interaccion_tercero` (sin sucursal) no se quita: la lista de interacciones del tercero toma de él el orden por `momento`.
- «Vencida/hoy» salen del día local de la sucursal, no del UTC.
- Ni bitácora ni registro llevan el texto de `resumen`, `asunto` ni `resultado`.
- Las pruebas que adelantan el reloj necesitan `VidaAccesoMinutos` y `VidaRenovacionMinutos` grandes.
- Cierres de VEN sin función sobre la columna: convertida por `actualizado_en` en [Inicio, FinExcluido); vencida por `vigente_hasta` entre Desde-1 y Hasta-1; perdida = menor entre día de `actualizado_en` y `vigente_hasta`+1. No hay índice sobre `actualizado_en`: si el volumen lo pide, migración `ven/` nueva (fuera de la reserva).
- Prueba de volumen: `PLATAFORMA_VOLUMEN_CRM=1` (no corre en la CI).
- `sinResponsable=true` solo con `estado=abierta` (422 `core.datos_invalidos`, IT-310, H-7). La pantalla `P/crm/tareas.ts` aún permite marcarlo en «Cerradas»: pendiente, fuera de la reserva de IT-310.

## Lectura con el módulo apagado (IT-260, DEC-212)

Con CRM apagado solo responden `GET /interacciones`, `/interacciones/{id}`, `/tareas`, `/tareas/{id}` y `/seguimiento`. `/responsables`, `/pendientes` e `/indicadores` quedan negadas. Esas rutas llevan `.LecturaHistorica()`; permiso, tipo de PC y aislamiento siguen igual. Una ruta nueva nace negada; la lista está en `docs/borradores/rutas-lectura-modulo-apagado.md`.
