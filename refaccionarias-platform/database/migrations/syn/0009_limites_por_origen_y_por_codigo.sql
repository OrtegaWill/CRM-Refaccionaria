-- syn/0009: limite de desafios por origen e intentos de activacion contados tambien por codigo (DEC-212, N-06 y N-07; IT-246).
-- syn_desafio.origen: direccion de red que pidio el desafio mientras no se conteste con una firma valida; despues queda nulo.
-- syn_intento_activacion.resumen_codigo: resumen SHA-256 del codigo intentado; nulo si no tenia forma de codigo.
ALTER TABLE syn_desafio
  ADD COLUMN origen VARCHAR(64) COLLATE utf8mb4_bin NULL,
  ADD INDEX ix_syn_desafio_origen_creado_en (origen, creado_en),
  ADD CONSTRAINT ck_syn_desafio_origen CHECK (origen IS NULL OR CHAR_LENGTH(origen) > 0);

ALTER TABLE syn_intento_activacion
  ADD COLUMN resumen_codigo BINARY(32) NULL,
  ADD INDEX ix_syn_intento_activacion_resumen_codigo_ocurrido_en (resumen_codigo, ocurrido_en),
  ADD INDEX ix_syn_intento_activacion_ocurrido_en (ocurrido_en);
