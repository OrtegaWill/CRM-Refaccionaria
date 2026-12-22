-- NFR-INT-04 (IT-777): llaves foraneas de CRM. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- crm_interaccion.contacto_id -> ter_contacto: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_crm_interaccion_contacto_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_crm_interaccion_contacto_id;
CREATE TEMPORARY TABLE llave_huerfana_crm_interaccion_contacto_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_crm_interaccion_contacto_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_crm_interaccion_contacto_id SELECT COUNT(*) FROM crm_interaccion x LEFT JOIN ter_contacto p ON p.id = x.contacto_id WHERE x.contacto_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_crm_interaccion_contacto_id;
ALTER TABLE crm_interaccion
  ADD CONSTRAINT fk_crm_interaccion_contacto_id FOREIGN KEY (contacto_id) REFERENCES ter_contacto (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- crm_oportunidad.motivo_cierre_id -> core_motivo: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_crm_oportunidad_motivo_cierre_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_crm_oportunidad_motivo_cierre_id;
CREATE TEMPORARY TABLE llave_huerfana_crm_oportunidad_motivo_cierre_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_crm_oportunidad_motivo_cierre_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_crm_oportunidad_motivo_cierre_id SELECT COUNT(*) FROM crm_oportunidad x LEFT JOIN core_motivo p ON p.id = x.motivo_cierre_id WHERE x.motivo_cierre_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_crm_oportunidad_motivo_cierre_id;
ALTER TABLE crm_oportunidad
  ADD CONSTRAINT fk_crm_oportunidad_motivo_cierre_id FOREIGN KEY (motivo_cierre_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;
