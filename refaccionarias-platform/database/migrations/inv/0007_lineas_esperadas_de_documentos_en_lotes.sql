-- IT-876b (SPEC-SYN-002 7.3; DEC-318): el central guarda cuantas lineas espera el hecho de un conteo o de un ajuste que viajo en lotes (lineas_esperadas, el lineasTotales del evento
-- principal) y cuando se completo (completado_en: la hora del evento que dejo todas las lineas). Nulo en ambos: el documento no viajo en lotes. Son columnas del central; no viajan
-- en las filas de los eventos ni en la linea base (no estan en TablasReplicadas). Ninguna migracion integrada se edita.
ALTER TABLE inv_conteo
  ADD COLUMN lineas_esperadas INT NULL,
  ADD COLUMN completado_en DATETIME(3) NULL,
  ADD CONSTRAINT ck_inv_conteo_lineas_esperadas CHECK (lineas_esperadas IS NULL OR lineas_esperadas > 0);

ALTER TABLE inv_ajuste
  ADD COLUMN lineas_esperadas INT NULL,
  ADD COLUMN completado_en DATETIME(3) NULL,
  ADD CONSTRAINT ck_inv_ajuste_lineas_esperadas CHECK (lineas_esperadas IS NULL OR lineas_esperadas > 0);
