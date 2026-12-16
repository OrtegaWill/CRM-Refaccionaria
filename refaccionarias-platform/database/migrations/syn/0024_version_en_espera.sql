-- syn/0024: version en espera de confirmacion en la sucursal (enmienda de la politica de precios E7 y F4; SPEC-SYN-002 §8.5 «Aplicar o diferir»;
-- DEC-284 N3, DEC-286; IT-704).

-- Sucursal: estado en_espera (la version paso la validacion, pero la proporcion de precios que cambian frente a la ACTIVA pasa el umbral de la
-- sucursal; se sigue vendiendo con la anterior hasta que alguien la confirme o la rechace). La medicion la hace la sucursal con sus datos:
-- proporcion_pct (proporcion x 100, de 0 a 100), precios_cambian y precios_comparados (pares concepto x lista); en_espera_desde, cuando quedo en espera.
ALTER TABLE syn_version_recibida DROP CHECK ck_syn_version_recibida_estado;
ALTER TABLE syn_version_recibida
  ADD COLUMN proporcion_pct DECIMAL(7,4) NULL AFTER motivo,
  ADD COLUMN precios_cambian INT NULL AFTER proporcion_pct,
  ADD COLUMN precios_comparados INT NULL AFTER precios_cambian,
  ADD COLUMN en_espera_desde DATETIME(3) NULL AFTER precios_comparados,
  ADD CONSTRAINT ck_syn_version_recibida_estado CHECK (estado IN ('descargando', 'validada', 'en_espera', 'activa', 'rechazada')),
  ADD CONSTRAINT ck_syn_version_recibida_proporcion_pct CHECK (proporcion_pct IS NULL OR proporcion_pct BETWEEN 0 AND 100),
  ADD CONSTRAINT ck_syn_version_recibida_precios_cambian CHECK (precios_cambian IS NULL OR precios_cambian >= 0),
  ADD CONSTRAINT ck_syn_version_recibida_precios_comparados CHECK (precios_comparados IS NULL OR precios_comparados >= 0);

-- Central: lo que la sucursal informa (el latido lo lleva con IT-705) tambien puede ser en_espera.
ALTER TABLE syn_version_sucursal DROP CHECK ck_syn_version_sucursal_estado;
ALTER TABLE syn_version_sucursal
  ADD CONSTRAINT ck_syn_version_sucursal_estado CHECK (estado IN ('activa', 'en_espera', 'rechazada'));

-- Umbral de la sucursal: porcentaje de precios que cambian por encima del cual la version espera confirmacion. Es dato de la sucursal y NO viaja
-- en la version (E7: si viajara, quien publica podria subirlo en la misma publicacion). Sin valor por omision: el dato lo fija el dueno (pendiente
-- de dato); vacio = la version se activa como siempre, sin pedir confirmacion.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000704001'), 'syn.version.confirmar_si_cambian_pct', 'syn',
   'Porcentaje de precios que cambian por encima del cual una version del central espera confirmacion en la sucursal. Vacio: se activa sin pedirla.', 'decimal', NULL, 0, 100, 'sucursal', '', UTC_TIMESTAMP(3));
