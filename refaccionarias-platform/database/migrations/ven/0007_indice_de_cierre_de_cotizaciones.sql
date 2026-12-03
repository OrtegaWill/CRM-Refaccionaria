-- ven/0007: indice del cierre de cotizaciones (SPEC-CRM-001 §6.1, metas de tiempo del punto 13; IT-070). Los indicadores cuentan las convertidas y las perdidas de la sucursal
-- por actualizado_en: sin este indice se leen de la tabla todas las filas de ese estado para mirar la fecha; con el, el conteo de convertidas se resuelve en el indice.
CREATE INDEX ix_ven_cotizacion_empresa_id_sucursal_id_estado_actualizado_en ON ven_cotizacion (empresa_id, sucursal_id, estado, actualizado_en);
