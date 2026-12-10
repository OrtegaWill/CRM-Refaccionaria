-- core/0021: zona horaria propia de la sucursal (SPEC-SYN-002 §15 T6, IT-476).
-- Nula = hereda la zona de la empresa. No se siembra ninguna zona y ninguna fila existente cambia.
ALTER TABLE core_sucursal
    ADD COLUMN zona_horaria VARCHAR(64) NULL AFTER nombre,
    ADD CONSTRAINT ck_core_sucursal_zona_horaria CHECK (zona_horaria IS NULL OR CHAR_LENGTH(TRIM(zona_horaria)) > 0);
