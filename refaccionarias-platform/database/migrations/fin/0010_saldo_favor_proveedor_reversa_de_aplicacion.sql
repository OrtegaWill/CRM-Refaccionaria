-- fin/0010: reversa autorizada de la aplicacion de un saldo a favor de proveedor (SPEC-FIN-002 §5.2 y §12 T6, IT-407).
-- La aplicacion (y su reversa, que es otra fila con compensa_a_id) guarda el motivo y la autorizacion de la reversa. Sin llave foranea a core_motivo ni a la autorizacion (modelo-logico §8): se validan al escribir.
-- operacion_id pasa a ser unico por empresa (aplicacion o reversa): la repeticion de una operacion no duplica el efecto. La tabla no tenia filas: F1 no la escribia.
ALTER TABLE fin_saldo_favor_proveedor_aplicacion
  ADD COLUMN motivo_id BINARY(16) NULL AFTER operacion_id,
  ADD COLUMN autorizacion_id BINARY(16) NULL AFTER motivo_id,
  ADD CONSTRAINT uq_fin_saldo_favor_proveedor_aplicacion_empresa_id_operacion_id UNIQUE (empresa_id, operacion_id),
  ADD CONSTRAINT ck_fin_saldo_favor_proveedor_aplicacion_reversa CHECK (compensa_a_id IS NULL OR motivo_id IS NOT NULL),
  DROP INDEX ix_fin_saldo_favor_proveedor_aplicacion_empresa_id_operacion_id;
