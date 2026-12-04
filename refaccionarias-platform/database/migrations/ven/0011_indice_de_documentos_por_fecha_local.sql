-- ven/0011: indice de la consulta de documentos por fecha local de IDocumentosParaIntegracion (SPEC-FIS-001 §6.1, C1; IT-074).
-- Sigue el filtro (empresa, sucursal, rango de fecha_local) y el orden (fecha_local, id) con que se pagina: sin el, cada pagina recorre y ordena
-- todos los documentos de la sucursal. Medido antes y despues con 200,000 documentos (IndiceDeDocumentosPorFechaPruebas).
CREATE INDEX ix_ven_documento_empresa_id_sucursal_id_fecha_local_id ON ven_documento (empresa_id, sucursal_id, fecha_local, id);
