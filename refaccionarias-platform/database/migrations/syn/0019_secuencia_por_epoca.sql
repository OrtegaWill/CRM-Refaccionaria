-- syn/0019: la secuencia de la bandeja de salida es unica por sucursal Y epoca (SPEC-SYN-002 §8.9; IT-618).
-- Al restaurar un respaldo, el comando nueva-epoca sube la epoca y renumera desde 1 los eventos pendientes; los ya enviados de la epoca
-- anterior se quedan hasta que la purga los quite. Con la llave vieja (sucursal_id, secuencia) los numeros de la epoca nueva chocarian
-- con ellos. No depende de syn/0018: solo toca syn_bandeja_salida, que 0018 no usa.

ALTER TABLE syn_bandeja_salida
  ADD CONSTRAINT uq_syn_bandeja_salida_sucursal_id_epoca_secuencia UNIQUE (sucursal_id, epoca, secuencia),
  DROP INDEX uq_syn_bandeja_salida_sucursal_id_secuencia;
