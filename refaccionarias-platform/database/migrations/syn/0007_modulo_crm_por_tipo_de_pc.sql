-- syn/0007: modulo de seguimiento (crm) en los tipos de PC que ya abren ventas o caja (IT-060, SPEC-CRM-001 §6.1 punto 4, T5; DEC-095 y DEC-124). Caja y
-- mostrador; administracion ya admite todo (*). Quien ve que lo decide el permiso. Mismo patron de syn/0006.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20015'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'crm', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20016'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'crm', UTC_TIMESTAMP(3));
