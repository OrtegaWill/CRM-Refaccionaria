-- core/0022: la empresa dueña de la organización (IT-482, IT-464 m4). Solo la empresa dueña escribe, por sincronización, la fila de su organización y
-- los parámetros de nivel organización; las demás empresas de la organización solo pueden traerlos iguales. Dueña = la primera empresa registrada
-- de la organización (decisión de Ortega, 2026-12-09). Se rellena con la empresa más antigua (creado_en, id); una organización sin empresa queda nula.
ALTER TABLE core_organizacion
    ADD COLUMN empresa_duena_id BINARY(16) NULL AFTER activo,
    ADD CONSTRAINT fk_core_organizacion_empresa_duena_id FOREIGN KEY (empresa_duena_id) REFERENCES core_empresa (id);

UPDATE core_organizacion o
   SET o.empresa_duena_id = (SELECT e.id FROM core_empresa e WHERE e.organizacion_id = o.id ORDER BY e.creado_en, e.id LIMIT 1)
 WHERE o.empresa_duena_id IS NULL;
