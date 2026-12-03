-- core/0011: solicitud reservada para quien autoriza (DEC-153; IT-045).
-- reservada: el valor, el limite, la descripcion y los detalles de la solicitud los lee solo quien puede autorizarla; quien la pidio sin ese permiso
-- recibe una respuesta sin ellos (428, repeticion y consultas). Se guardan completos para quien autoriza. Las filas anteriores quedan en 0.
ALTER TABLE core_autorizacion
  ADD COLUMN reservada TINYINT(1) NOT NULL DEFAULT 0 AFTER motivo_requerido,
  ADD CONSTRAINT ck_core_autorizacion_reservada CHECK (reservada IN (0, 1));
