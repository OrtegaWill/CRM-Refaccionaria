# CRM (seguimiento) — resumen

SPEC-CRM-001 §6.1 (DEC-165). Depende solo de TER. Servidor: `Crm.Api`, `Crm.Aplicacion` (SQL directo), `Crm.Dominio`, `Crm.Contratos`. Parte 1 hecha (IT-060); la parte 2 suma cotizaciones por seguir e indicadores.

## Rutas (`/api/v1/crm`, todas `Cache-Control: no-store`)
`POST|GET /interacciones`, `GET /interacciones/{id}`; `POST|GET /tareas`, `GET|PUT /tareas/{id}`, `POST /tareas/{id}/reasignar|cerrar`; `GET /responsables`; `GET /pendientes`. Sin DELETE. Lecturas con `.ConSesion()` y uno de los dos permisos (lo comprueba el caso de uso).

## Contratos
Usa: `ITerceros`, `IContactos` (nuevo, TER), `IUsuarios`, `IUsuariosConPermiso` y `IModulosDeEmpresa` (nuevos, CORE), `IParametros`, `IZonaDeLaSucursal`, `IBitacora`, `IEventos`. Ofrece `ISeccionHistorialTercero` («Seguimiento»). `relacionado` responde 422 hasta la parte 2 (no hay fuentes).

## Tablas (`database/migrations/crm/0001`)
`crm_interaccion` (Leer, Insertar) y `crm_tarea` (Leer, Insertar, Actualizar). Parámetros `crm.recordatorio_dias`, `crm.seguimiento_vencidas_dias`, `crm.tarea_automatica_por_vencer`.

## Tarea programada `crm.tareas.revisar`
`TareaDeRecordatoriosDeCrm` (`Plataforma:Crm:TareasProgramadas=false` la apaga). Paso 1: `crm.tarea.vencida` una vez por tarea y fecha, sin subir `version`.

## Orden de bloqueos
Corregir, reasignar y cerrar: `SELECT … FOR UPDATE` de la tarea (id, empresa, sucursal); una sola fila.

## Trampas
- «Vencida/hoy» salen del día local de la sucursal, no del UTC.
- Ni bitácora ni registro llevan el texto de `resumen`, `asunto` ni `resultado`.
- Las pruebas que adelantan el reloj necesitan `VidaAccesoMinutos` y `VidaRenovacionMinutos` grandes.
