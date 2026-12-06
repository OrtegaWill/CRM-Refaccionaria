# Dudas de negocio y técnicas de los borradores V1-c

Estado: borrador para Ortega (DEC-237). Quien programa no resuelve estas dudas (regla 1). Cada una trae recomendación y fuente; si se acepta la recomendación, se registra en `registro-decisiones.md`.

## SPEC-CRM-002

| # | Pregunta | Recomendación | Fuente |
|---|---|---|---|
| N1 | Datos mínimos de un prospecto | Nombre y un medio de contacto (teléfono o correo); el resto opcional | FR-CRM-008; BR-TER-001 |
| N2 | Lista de orígenes del prospecto (mostrador, referido, etc.) | Lista configurable por empresa, sin valores sembrados; el cliente la define | FR-CRM-008 (no fija valores) |
| N3 | Etapas del embudo y quién las cambia | Etapas configurables por empresa; semilla mínima por confirmar con el cliente; las edita solo el Administrador de empresa | FR-CRM-011; `permisos.md` §3.4 |
| N4 | Probabilidad: ¿por etapa (base) o capturada por oportunidad? | Base por etapa, editable por oportunidad | FR-CRM-010 |
| N5 | ¿Una oportunidad puede regresar a una etapa anterior? | Sí, con historial; cerrada nunca reabre | FR-CRM-010; estilo SPEC-CRM-001 §3 |
| N6 | ¿El embudo muestra monto ponderado por probabilidad? | Mostrar ambos, el ponderado rotulado como estimación | FR-CRM-010 |
| N7 | Monedas distintas en el embudo | Totales por moneda, sin conversión; no se inventa tipo de cambio | `core_moneda`; sin requisito de conversión |
| N8 | Recordatorio por bandeja: ¿cuándo y cuántas veces? | Una vez al estar por vencer (`crm.recordatorio_dias`) y una al vencer, por tarea y fecha | FR-CRM-003; SPEC-CRM-001 §7 |
| N9 | Consentimiento por canal y aviso de privacidad de prospectos | Registrar consentimiento solo cuando exista canal externo (V2); en V1 solo el aviso de privacidad vigente de la empresa | G-CRM-09; G-CORE-12; FR-CRM-013 es V2 |
| N10 | ¿Qué ve y administra un vendedor, y un asesor de servicio? | Vendedor: lo suyo; supervisor y gerente: la sucursal; el asesor, solo lo que nace del taller | `permisos.md` §3.4 (`crm.oportunidad.administrar`: P para Vendedor y Asesor) |
| N11 | Criterios de segmentación admitidos | Clasificación, zona, roles, unidades y compras en un periodo; sin etiquetas libres hasta confirmarlo | FR-CRM-012; G-CRM-03 (menciona etiquetas, volumen) |
| N12 | Definición de «cliente sin compra en un periodo» y periodo base | Cliente con rol `cliente` sin venta confirmada en N días; N lo captura el usuario al consultar, sin valor fijo | FR-CRM-014; G-CRM-11 («inactivos» sin plazo) |

| # (técnica) | Pregunta | Recomendación | Fuente |
|---|---|---|---|
| T1 | Compras para segmentos e indicadores sin que CRM llame a VEN | Puerto en TER (como `IDocumentosPorSeguir`), implementado por VEN | CLAUDE.md regla 3; SPEC-CRM-001 §6.1 punto 2 |
| T2 | Tareas por eventos del taller sin entrega de eventos a otro módulo | No se programan hasta que exista el mecanismo (cursor por módulo) | SPEC-SYN-002 T4; DEC-209 D19 |
| T3 | Evento de próximo servicio (FR-TAL-049) no definido | La especificación de taller V1 lo define; CRM escucha | FR-CRM-007; FR-TAL-049 |
| T4 | ¿`crm_prospecto_dato` va aparte o en TER? | En CRM; TER solo guarda el rol | BR-CRM-001; catálogo de tablas (CRM no escribe en TER) |

## SPEC-CORE-003 (avisos)

| # | Pregunta | Recomendación | Fuente |
|---|---|---|---|
| A1 | ¿A quién se dirige un aviso? | Usuario o rol de una sucursal; no varios usuarios sueltos | FR-CORE-017 |
| A2 | Severidad (`info`, `atencion`, `critica`) | Aceptar las tres; la crítica no se oculta con «leer todos» | FR-CORE-017 (no la fija) |
| A3 | ¿Aviso en tiempo real o al abrir/cambiar de pantalla? | Al abrir y cambiar de pantalla en V1; sin empuje | Local-first; DEC-209 D17 |
| A4 | Cuántos días se conservan los leídos y si caducan | Sin cifra propuesta: la fija el dueño; el sistema la guarda como parámetro | Dato del negocio (no inventar) |
| A5 | Si falla publicar, ¿se cancela la operación de negocio? | No: la operación manda; el aviso se reintenta | Regla 11 (evento en la misma transacción) |
| A6 | Qué datos puede llevar el texto | Ninguno sensible (costos, márgenes, fiscales, personales completos) | BR-CORE-003; SPEC-CORE-002 §9 |

| # (técnica) | Pregunta | Recomendación | Fuente |
|---|---|---|---|
| T1 | Ajustar `core_aviso` (ya existe en `core/0005`) | Revisar columnas contra §4 y migrar con la siguiente numeración libre | Matriz de trazabilidad FR-CORE-017 |
| T2 | Aviso a rol evaluado al leer o al publicar | Al leer | Evita perder avisos de quien entra después |
| T3 | Cuenta que purga | Cuenta de mantenimiento con `Borrar` solo en avisos | SPEC-CORE-002 §9; privilegios sin `Borrar` por defecto |
