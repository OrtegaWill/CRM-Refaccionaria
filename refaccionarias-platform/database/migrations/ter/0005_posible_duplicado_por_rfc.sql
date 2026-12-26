-- ter/0005: marca de posible duplicado por identificador fiscal (DEC-305 P8; SPEC-SYN-002 §9.1; SPEC-TER-001; IT-834).
-- posible_duplicado: lo marca solo el central cuando aplica un tercero cuyo identificador fiscal ya tiene otro tercero de la empresa
-- (eventos y linea base); la captura local nunca lo marca, asi que sigue bloqueada por la llave unica. No bloquea operaciones ni fusiona.
-- clave_fiscal_unica (generada): el identificador fiscal solo cuenta para la unicidad si el tercero no esta marcado ni fusionado. 'fusionado' aun no es un
-- estado valido (ck_ter_tercero_estado lo impide); se nombra aqui para que una iteracion posterior no tenga que cambiar la columna.
-- Aditiva y compatible con codigo anterior: la columna nueva tiene DEFAULT 0 y la llave unica sigue rechazando el mismo RFC entre no marcados.
-- Orden de despliegue: se migra primero el central (acepta duplicados con marca); las sucursales despues, sin cambiar lo que ya capturan.
-- Datos existentes: ningun tercero queda marcado y clave_fiscal_unica = identificador_fiscal_clave, que ya era unica por empresa: la llave nueva no puede fallar.
-- El nombre de la llave conserva «identificador_fiscal»: la importacion de TER (AplicadorDeImportacion) distingue el RFC repetido por ese texto del error.
-- Se conserva un indice no unico sobre el RFC crudo para las busquedas de duplicados.
ALTER TABLE ter_tercero
  ADD COLUMN posible_duplicado TINYINT(1) NOT NULL DEFAULT 0 AFTER incompleto,
  ADD COLUMN clave_fiscal_unica VARCHAR(20) GENERATED ALWAYS AS (IF(posible_duplicado = 1 OR estado = 'fusionado', NULL, identificador_fiscal_clave)) STORED AFTER identificador_fiscal_clave,
  ADD CONSTRAINT ck_ter_tercero_posible_duplicado CHECK (posible_duplicado IN (0, 1)),
  ADD INDEX ix_ter_tercero_empresa_id_identificador_fiscal_clave (empresa_id, identificador_fiscal_clave),
  DROP INDEX uq_ter_tercero_empresa_id_identificador_fiscal_clave,
  ADD CONSTRAINT uq_ter_tercero_empresa_id_identificador_fiscal_unica UNIQUE (empresa_id, clave_fiscal_unica);
