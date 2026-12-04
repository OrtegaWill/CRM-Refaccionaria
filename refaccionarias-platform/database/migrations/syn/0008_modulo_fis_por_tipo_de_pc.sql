-- syn/0008: modulo de facturacion (fis) en mostrador y caja (IT-073, SPEC-FIS-001 §6.1 punto 17, T5; DEC-095 y DEC-124). Administracion ya admite todo (*).
-- Quien ve que lo decide el permiso. Mismo patron de syn/0007.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20017'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'fis', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20018'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'fis', UTC_TIMESTAMP(3));
