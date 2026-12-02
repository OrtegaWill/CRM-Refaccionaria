-- syn/0003: el nombre de una PC es unico solo entre las no revocadas de la sucursal (DEC-112, 2; SPEC-SYN-001 §7).
-- Una PC revocada es definitiva y sigue en la tabla (BR-CORE-005), pero su nombre queda libre. nombre_vigente es una columna generada:
-- vale el nombre mientras la PC no esta revocada y NULL cuando lo esta; un indice unico admite varios NULL, asi que solo compiten las
-- demas. Con dos altas a la vez del mismo nombre, la base deja una sola (la otra recibe un error de clave duplicada).
-- El indice nuevo se crea antes de quitar el anterior porque la llave foranea de sucursal_id necesita un indice que empiece por ella.

ALTER TABLE syn_dispositivo
  ADD COLUMN nombre_vigente VARCHAR(100) GENERATED ALWAYS AS (CASE WHEN estado = 'revocada' THEN NULL ELSE nombre END) VIRTUAL;

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT uq_syn_dispositivo_sucursal_id_nombre_vigente UNIQUE (sucursal_id, nombre_vigente);

ALTER TABLE syn_dispositivo
  DROP INDEX uq_syn_dispositivo_sucursal_id_nombre;
