-- core/0029: la marca de la instalación guarda también cuál es la sucursal de ESTA base (IT-727a, DEC-293). Una base de sucursal puede tener hermanas
-- (las versiones de CORE traen todas las de la empresa), así que contar filas no dice cuál es la propia. Clave nueva «sucursal_local»: el identificador
-- (36 caracteres) de la sucursal local; la fija primera-configuracion o, en una sucursal «nueva», el enlace con el central. Sin fila no cambia nada.
ALTER TABLE core_instalacion_marca DROP CHECK ck_core_instalacion_marca_valor;
ALTER TABLE core_instalacion_marca ADD CONSTRAINT ck_core_instalacion_marca_valor CHECK (
  (clave = 'tipo' AND valor IN ('productiva', 'demo'))
  OR (clave = 'catalogos' AND valor IN ('no_solicitados', 'cargados', 'pendientes'))
  OR (clave = 'sucursal_local' AND CHAR_LENGTH(valor) = 36));
