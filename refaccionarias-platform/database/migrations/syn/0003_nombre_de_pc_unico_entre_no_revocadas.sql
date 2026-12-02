-- syn/0003: el nombre de una PC es unico solo entre las no revocadas de la sucursal (DEC-112, 2; SPEC-SYN-001 §7).
-- Una PC revocada es definitiva y sigue en la tabla (BR-CORE-005), pero su nombre queda libre. nombre_vigente es una columna generada:
-- vale el nombre mientras la PC no esta revocada y NULL cuando lo esta; un indice unico admite varios NULL, asi que solo compiten las
-- demas. Con dos altas a la vez del mismo nombre, la base deja una sola (la otra recibe un error de clave duplicada).
-- (Los modulos admitidos por tipo se amplian al final de este guion.)
-- El indice nuevo se crea antes de quitar el anterior porque la llave foranea de sucursal_id necesita un indice que empiece por ella.

ALTER TABLE syn_dispositivo
  ADD COLUMN nombre_vigente VARCHAR(100) GENERATED ALWAYS AS (CASE WHEN estado = 'revocada' THEN NULL ELSE nombre END) VIRTUAL;

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT uq_syn_dispositivo_sucursal_id_nombre_vigente UNIQUE (sucursal_id, nombre_vigente);

ALTER TABLE syn_dispositivo
  DROP INDEX uq_syn_dispositivo_sucursal_id_nombre;

-- Modulos de clientes (ter) y catalogo (cat) que admite cada tipo de terminal (DEC-124, sobre DEC-095): mostrador consulta clientes,
-- caja y almacen consultan clientes y catalogo. Administracion ya admite todo (*) y taller no cambia. Mismo patron de syn/0001.
INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000a'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'ter', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000b'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'ter', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000c'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'cat', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000d'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'cat', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a2000e'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'ter', UTC_TIMESTAMP(3));
