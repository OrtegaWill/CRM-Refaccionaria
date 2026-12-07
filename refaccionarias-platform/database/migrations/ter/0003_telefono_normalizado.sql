-- ter/0003: telefono normalizado para detectar duplicados (BR-TER-001; SPEC-CRM-002 §6.1; IT-412).
-- telefono_clave y telefono_alterno_clave: solo los digitos del telefono (nulo si no tiene ninguno), generadas: no se escriben.
-- Permiten comparar "555 000 1111" con "5550001111" con indice, sin normalizar fila por fila en cada busqueda.
ALTER TABLE ter_contacto
  ADD COLUMN telefono_clave VARCHAR(30) GENERATED ALWAYS AS (NULLIF(REGEXP_REPLACE(telefono, '[^0-9]', ''), '')) STORED AFTER telefono_alterno,
  ADD COLUMN telefono_alterno_clave VARCHAR(30) GENERATED ALWAYS AS (NULLIF(REGEXP_REPLACE(telefono_alterno, '[^0-9]', ''), '')) STORED AFTER telefono_clave,
  ADD INDEX ix_ter_contacto_empresa_id_telefono_clave (empresa_id, telefono_clave),
  ADD INDEX ix_ter_contacto_empresa_id_telefono_alterno_clave (empresa_id, telefono_alterno_clave);
