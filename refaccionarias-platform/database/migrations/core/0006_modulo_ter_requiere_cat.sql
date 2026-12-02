-- core/0006: TER depende de CAT por contrato, para validar la lista de precios de las condiciones de un cliente (DEC-115 punto 3, IT-023).
-- Un modulo no se habilita sin sus dependencias obligatorias ni se deshabilita si otro habilitado lo requiere (BR-CORE-008): ahora TER requiere CAT.
UPDATE core_modulo SET requiere = 'core,cat', version = version + 1 WHERE codigo = 'ter';
