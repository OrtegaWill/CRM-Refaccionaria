ALTER TABLE core_prueba_base ADD COLUMN activo TINYINT(1) NOT NULL DEFAULT 1;
INSERT INTO core_prueba_base (id, nombre) VALUES (UNHEX('00000000000000000000000000000001'), 'dato de referencia');
