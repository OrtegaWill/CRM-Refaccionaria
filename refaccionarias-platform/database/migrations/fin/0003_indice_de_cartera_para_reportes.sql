-- SPEC-REP-001 §6.1 punto 5 (IT-056 parte 2): la cartera abierta se lee sin recorrer los documentos saldados.
CREATE INDEX ix_fin_documento_cobrar_cartera ON fin_documento_cobrar (empresa_id, sucursal_id, saldo, tercero_id, vence);
