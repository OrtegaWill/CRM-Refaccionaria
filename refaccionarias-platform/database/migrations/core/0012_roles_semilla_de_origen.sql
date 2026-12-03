-- core/0012: roles semilla de origen de la primera entrega (IT-053; permisos.md 2 y 3; DEC-053, DEC-099).
-- Una instalacion nueva trae ya los roles de mostrador, almacen, compras y direccion, ademas del Administrador de empresa. Los demas
-- roles de permisos.md llegan con su modulo. Un rol semilla no pertenece a ninguna empresa y no se edita:
-- se copia para modificarlo (SPEC-CORE-001 7). Aqui solo se crea el rol, con identificador fijo: lo que concede cada uno lo declara cada
-- modulo en su permiso (RolesSemilla) y CORE lo registra al arrancar, sin tocar roles de empresa aunque se llamen igual.
-- Idempotente: si el rol semilla ya existe por nombre, no se vuelve a crear. El alcance por omision de cada rol (empresa o sucursal)
-- lo elige quien asigna el rol; no hay columna para guardarlo.

INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en)
SELECT r.id, NULL, r.nombre, 1, UTC_TIMESTAMP(3)
FROM (
  SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040002') AS id, 'Gerente de sucursal' AS nombre
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040003'), 'Supervisor'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040004'), 'Vendedor'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040005'), 'Cajero'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040006'), 'Almacenista'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040007'), 'Comprador'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040008'), 'Administrativo'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040009'), 'Dirección (consulta)'
) AS r
WHERE NOT EXISTS (SELECT 1 FROM core_rol x WHERE x.es_semilla = 1 AND x.nombre = r.nombre);
