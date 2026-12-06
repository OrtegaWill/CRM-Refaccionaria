-- syn/0010: modulos por tipo de PC para el taller (IT-388, OC-06; SPEC-TAL-001 §6.1 punto 2 y modelo comun F; SPEC-TAL-003 §6.1 T8; DEC-095, DEC-124 y DEC-128 punto 3).
-- En una sola migracion: el tipo Taller admite ademas ter y cat (clientes, unidades y conceptos de la orden) y aut (la configuracion vehicular de la unidad, T3);
-- los tipos Almacen y Caja admiten ademas tal (surtido y entrega de refacciones del taller, T8). Mostrador y Administracion no cambian (Administracion ya admite todo).
-- Quien ve que lo decide el permiso. Mismo patron de syn/0007. Taller = aut, cat, tal, ter; Almacen suma tal; Caja suma tal.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20019'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'ter', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20020'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'cat', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20021'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'aut', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20022'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'tal', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20023'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'tal', UTC_TIMESTAMP(3));
