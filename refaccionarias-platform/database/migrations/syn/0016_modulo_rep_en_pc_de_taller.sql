-- syn/0016: el tipo de PC Taller admite reportes (rep) para el panel de indicadores del taller (IT-581, REP OC-32; SPEC-TAL-005 §5.2; DEC-265 D5; DEC-095 y DEC-124).
-- Quien ve que lo decide el permiso. Mismo patron de syn/0006.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20024'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'rep', UTC_TIMESTAMP(3));
