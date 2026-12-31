-- core/0030: los textos que sembró core/0005 en los parámetros, las monedas y las formas de pago de la plataforma, sin «(valor de prueba)» y con sus
-- acentos (IT-1339). core/0005 no se edita: ya está aplicada en las sucursales y su huella no puede cambiar (estrategia-migraciones, regla 5: un error
-- se corrige con otra migración). Solo cambia `descripcion`; claves, códigos, valores por omisión, límites, `version` y `actualizado_en` quedan igual,
-- como en ven/0006 y core/0010. Cada fila se busca por su id sembrado y su clave (o código) y solo se corrige si su descripción sigue siendo,
-- letra por letra, la que sembró core/0005: la comparación es binaria (las columnas heredan utf8mb4_0900_ai_ci, que no distingue acentos ni
-- mayúsculas), así que un texto que alguien ya cambió, aunque solo sea un acento, no se pisa. Repetirla no cambia nada: la segunda vez ninguna
-- fila tiene el texto viejo.
UPDATE core_parametro_definicion
SET descripcion = 'Permite que quien solicita una excepción la autorice él mismo (BR-CORE-011). Apagado por omisión.'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000c10001')
  AND codigo = 'core.autorizacion.autoautorizacion_permitida'
  AND descripcion COLLATE utf8mb4_bin = 'Permite que quien solicita una excepcion la autorice el mismo (BR-CORE-011). Apagado por omision.';

UPDATE core_parametro_definicion
SET descripcion = 'Minutos que vive una solicitud de autorización antes de vencer.'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000c10002')
  AND codigo = 'core.autorizacion.vigencia_minutos'
  AND descripcion COLLATE utf8mb4_bin = 'Minutos que vive una solicitud de autorizacion antes de vencer (valor de prueba).';

UPDATE core_parametro_definicion
SET descripcion = 'Tamaño máximo de un archivo cargado, en megabytes.'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000c10003')
  AND codigo = 'core.archivo.tamano_maximo_mb'
  AND descripcion COLLATE utf8mb4_bin = 'Tamano maximo de un archivo cargado, en megabytes (valor de prueba).';

UPDATE core_moneda
SET descripcion = 'Peso mexicano'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d10001')
  AND empresa_id IS NULL
  AND clave = 'MXN'
  AND descripcion COLLATE utf8mb4_bin = 'Peso mexicano (valor de prueba)';

UPDATE core_moneda
SET descripcion = 'Dólar estadounidense'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d10002')
  AND empresa_id IS NULL
  AND clave = 'USD'
  AND descripcion COLLATE utf8mb4_bin = 'Dólar estadounidense (valor de prueba)';

UPDATE core_forma_pago
SET descripcion = 'Efectivo'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d20001')
  AND empresa_id IS NULL
  AND clave = 'efectivo'
  AND descripcion COLLATE utf8mb4_bin = 'Efectivo (valor de prueba)';

UPDATE core_forma_pago
SET descripcion = 'Tarjeta'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d20002')
  AND empresa_id IS NULL
  AND clave = 'tarjeta'
  AND descripcion COLLATE utf8mb4_bin = 'Tarjeta (valor de prueba)';

UPDATE core_forma_pago
SET descripcion = 'Transferencia'
WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d20003')
  AND empresa_id IS NULL
  AND clave = 'transferencia'
  AND descripcion COLLATE utf8mb4_bin = 'Transferencia (valor de prueba)';
