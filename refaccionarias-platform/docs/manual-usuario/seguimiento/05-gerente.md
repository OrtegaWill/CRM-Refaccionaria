# Segmentos, etapas, equipo e indicadores

## Para qué sirve

Preparar el embudo, agrupar clientes con criterios, revisar las tareas de toda la sucursal y medir el seguimiento.

## Quién lo hace y qué permiso necesita

- Segmentos: **Crear y trabajar oportunidades de venta: avanzar, ganar y perder**. <!-- permiso: crm.oportunidad.administrar -->
- Etapas: **Configurar las etapas del embudo de oportunidades** (administrador de empresa). <!-- permiso: crm.etapa.administrar -->
- Equipo e indicadores: **Ver las tareas de toda la sucursal y los indicadores de seguimiento**. <!-- permiso: crm.actividad.consultar_todas -->

## Antes de empezar

- Para agrupar por clasificación, los terceros deben tener clasificaciones activas.

## Pasos

1. **Etapas** (en **Más opciones**). Seleccione **Nueva etapa**, escriba el **Nombre** (hasta 80 caracteres), el **Orden**, la **Probabilidad base (0 a 100)** y el **Tipo** (**Abierta**, **Ganada** o **Perdida**). Seleccione **Guardar**. Para cambiarla, ábrala: el tipo no se cambia y **Estado** puede quedar en **Desactivada**.

   ![Lista de etapas del embudo con su orden, probabilidad y tipo](imagenes/07-etapas.png)

2. **Segmentos** (en **Más opciones**). Seleccione **Nuevo segmento**, póngale **Nombre** y elija criterios: **Clasificaciones**, **Roles** (**Cliente**, **Proveedor**, **Prospecto**), **Con unidades** y **Compras en el periodo** (las dos fechas juntas). Sin criterios abarca a todos. Guarde. El botón **Ver terceros** muestra quiénes lo cumplen; escriba **Días sin compra (opcional)** y seleccione **Aplicar** (para eso el segmento debe incluir el rol **Cliente**).

   ![Lista de segmentos con sus criterios](imagenes/06-segmentos.png)

3. **Equipo** (en **Más opciones**). Revise las tareas de todos; filtre por **Responsable** o marque **Sin responsable activo** para hallar las que quedaron sin quien las atienda y reasígnelas.

   ![Tareas del equipo con el responsable de cada una](imagenes/08-equipo.png)

4. **Indicadores** (en **Más opciones**). Abre en el mes en curso. Cambie **Desde** y **Hasta** (hasta 366 días) y, si quiere ver clientes que no compran, escriba los días. Seleccione **Consultar**.

   ![Indicadores de tareas vencidas, conversión de cotizaciones y clientes sin compra](imagenes/09-indicadores.png)

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «La etapa tiene oportunidades abiertas y no se puede desactivar.» <!-- error: crm.etapa.en_uso --> | Hay oportunidades en esa etapa. | Muévalas o ciérrelas antes. |
| «Revise los criterios del segmento: alguno no es válido para este esquema.» <!-- error: crm.segmento.criterio_no_valido --> | Un criterio no se acepta. | Vuelva a elegir los criterios. |
| «El segmento abarca demasiados terceros para consultarlo. Acote los criterios o los días sin compra.» <!-- error: crm.segmento.demasiado_grande --> | El grupo es muy grande. | Agregue criterios. |
| «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> | Puede que ya haya un segmento con ese nombre, o que usara días sin compra sin el rol Cliente. | Cambie el nombre o el criterio. |

## Relacionado

- [Mover una oportunidad por el embudo](04-oportunidad-y-embudo.md)
- [Referencia por pantalla](referencia.md)
