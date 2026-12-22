-- NFR-INT-04 (IT-777): llaves foraneas de CRM. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- crm_interaccion.contacto_id -> ter_contacto: si hay filas huerfanas, falla con un mensaje propio («llave_huerfana_crm_interaccion_contacto_id») y no cambia nada.
SET @huerfanas = (SELECT COUNT(*) FROM crm_interaccion x LEFT JOIN ter_contacto p ON p.id = x.contacto_id WHERE x.contacto_id IS NOT NULL AND p.id IS NULL);
SET @sentencia = IF(@huerfanas > 0, 'SELECT * FROM llave_huerfana_crm_interaccion_contacto_id', 'DO 0');
PREPARE comprobar FROM @sentencia;
EXECUTE comprobar;
DEALLOCATE PREPARE comprobar;
ALTER TABLE crm_interaccion
  ADD CONSTRAINT fk_crm_interaccion_contacto_id FOREIGN KEY (contacto_id) REFERENCES ter_contacto (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- crm_oportunidad.motivo_cierre_id -> core_motivo: si hay filas huerfanas, falla con un mensaje propio («llave_huerfana_crm_oportunidad_motivo_cierre_id») y no cambia nada.
SET @huerfanas = (SELECT COUNT(*) FROM crm_oportunidad x LEFT JOIN core_motivo p ON p.id = x.motivo_cierre_id WHERE x.motivo_cierre_id IS NOT NULL AND p.id IS NULL);
SET @sentencia = IF(@huerfanas > 0, 'SELECT * FROM llave_huerfana_crm_oportunidad_motivo_cierre_id', 'DO 0');
PREPARE comprobar FROM @sentencia;
EXECUTE comprobar;
DEALLOCATE PREPARE comprobar;
ALTER TABLE crm_oportunidad
  ADD CONSTRAINT fk_crm_oportunidad_motivo_cierre_id FOREIGN KEY (motivo_cierre_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;
