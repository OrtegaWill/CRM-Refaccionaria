-- syn/0030: valor 'enclave' de proteccion (IT-861 parte B; ADR-018; DEC-276; enmienda de SPEC-SYN-001 §7, "Datos y reversa").
-- La llave del equipo de una Mac vive en el Secure Enclave y no se puede exportar: se registra como 'enclave'. Solo se agrega ese valor:
-- 'llavero' no entra (una llave en el llavero de macOS no se puede garantizar no exportable, hallazgo de la parte A de IT-861).
-- Solo cambia el CHECK de la columna: no modifica ni borra filas. Las que ya existen ('tpm', 'software', 'archivo' o NULL) lo siguen cumpliendo.
-- Reversa manual (fuera de esta carpeta): database/reversas/syn/0030_proteccion_enclave.reversa.sql.

ALTER TABLE syn_dispositivo
  DROP CHECK ck_syn_dispositivo_proteccion;

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT ck_syn_dispositivo_proteccion CHECK (proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo', 'enclave'));
