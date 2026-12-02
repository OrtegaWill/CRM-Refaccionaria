-- syn/0004: cada evento de la bandeja de salida dice de que operacion es (SPEC-SYN-002 §13.1, punto 3; DEC-139; IT-036).
-- Todos los eventos que una operacion escribe en su transaccion llevan el mismo operacion_id: el central los aplicara juntos.
-- Lo pone la operacion, no el modulo. Los eventos anteriores a esta columna se escribieron uno por uno, sin saber con cuales
-- compartian transaccion: cada uno queda como su propia operacion (su id). No lleva indice: los eventos de una operacion son
-- consecutivos en la secuencia de su sucursal, que ya esta indexada.

ALTER TABLE syn_bandeja_salida
  ADD COLUMN operacion_id BINARY(16) NULL AFTER secuencia;

UPDATE syn_bandeja_salida SET operacion_id = id WHERE operacion_id IS NULL;

ALTER TABLE syn_bandeja_salida
  MODIFY COLUMN operacion_id BINARY(16) NOT NULL;
