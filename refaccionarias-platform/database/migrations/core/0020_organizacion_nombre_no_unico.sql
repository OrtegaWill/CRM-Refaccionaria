-- core/0020: el nombre de la organizacion deja de ser unico (SPEC-SYN-002 §6, SC-034 T-j, IT-464).
-- En el central las tablas de negocio son las mismas de la sucursal y guardan varias organizaciones: dos clientes con el mismo nombre
-- no pueden chocar. Se quita en todas las bases (una sucursal tiene una sola organizacion; el identificador es quien distingue).
ALTER TABLE core_organizacion DROP INDEX uq_core_organizacion_nombre;
