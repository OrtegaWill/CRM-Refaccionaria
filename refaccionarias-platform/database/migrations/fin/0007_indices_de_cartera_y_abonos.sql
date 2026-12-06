-- fin/0007: indices para el orden de las listas de documentos por cobrar y de abonos de toda la empresa (SPEC-FIN-001 seccion 5.1; auditoria consultas-pos C5, IT-369). Solo agrega
-- indices: no cambia datos ni reglas. El primero sirve la lista sin filtro de estado (orden vence, fecha_documento, id) y acota el filtro de vencidos; el segundo, la lista filtrada por
-- estado (su nombre se corta en el limite de 64 caracteres de MySQL: empresa_id, estado, vence, fecha_documento, id); el tercero, los abonos del mas reciente al mas antiguo.
ALTER TABLE fin_documento_cobrar
  ADD INDEX ix_fin_documento_cobrar_empresa_id_vence_fecha_documento_id (empresa_id, vence, fecha_documento, id),
  ADD INDEX ix_fin_documento_cobrar_empresa_id_estado_vence_fecha_documento (empresa_id, estado, vence, fecha_documento, id);

ALTER TABLE fin_abono
  ADD INDEX ix_fin_abono_empresa_id_creado_en_id (empresa_id, creado_en, id);
