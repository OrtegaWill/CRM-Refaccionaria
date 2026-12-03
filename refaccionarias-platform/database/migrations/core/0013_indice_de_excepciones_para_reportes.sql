-- core/0013: indice para el reporte de excepciones (SPEC-REP-001 §5 y §6.1, IT-056, margenes y excepciones).
-- El indice actual de core_autorizacion empieza por estado y no sirve para «las autorizaciones solicitadas en el periodo de una sucursal», que es la consulta de excepciones.
-- Se confirmo con EXPLAIN con 200,000 filas (ver LEEME del modulo REP).
CREATE INDEX ix_core_autorizacion_empresa_id_sucursal_id_solicitada_en ON core_autorizacion (empresa_id, sucursal_id, solicitada_en, id);
