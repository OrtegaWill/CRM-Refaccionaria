-- cat/0003: indice para el orden de la lista de conceptos (SPEC-CAT-001 seccion 5.1; auditoria consultas-pos C1, IT-381). Solo agrega un indice: no cambia datos ni reglas.
-- La lista sin texto ordena por nombre e id dentro de la empresa; sin este indice leia todos los conceptos de la empresa y los ordenaba en memoria en cada pagina.
ALTER TABLE cat_concepto
  ADD INDEX ix_cat_concepto_empresa_id_nombre_id (empresa_id, nombre, id);
