-- syn/0005: modulos nuevos que abre cada tipo de terminal (DEC-144, complemento de DEC-095 y DEC-124; IT-040). El catalogo de la extension
-- (aut) en mostrador, caja y almacen, igual que el catalogo comercial; credito (fin) en caja, para cobrar abonos. Administracion ya admite
-- todo (*) y taller no cambia. El permiso del usuario se sigue exigiendo. Mismo patron de syn/0003.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000f'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'aut', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20010'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'aut', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20011'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'aut', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20012'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'fin', UTC_TIMESTAMP(3));
