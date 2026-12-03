-- syn/0006: modulo de reportes (rep) en los tipos de PC que ya abren ventas o caja (IT-056, SPEC-REP-001 §6.1; DEC-095 y DEC-124). Caja y
-- mostrador; administracion ya admite todo (*). Quien ve que lo decide el permiso. Mismo patron de syn/0005.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20013'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'rep', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20014'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'rep', UTC_TIMESTAMP(3));
