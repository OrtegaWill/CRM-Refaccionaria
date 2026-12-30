-- Reversa MANUAL de syn/0031 (salto de folios firmado). No la ejecuta el servidor: esta fuera de database/migrations/.
-- Se usa solo junto con volver a la version anterior del programa (ver database/LEEME.md). Se corre con el cliente mysql y una cuenta con
-- permiso de cambiar el esquema: mysql ... plataforma < 0031_salto_de_folios.reversa.sql
-- 1. Copia las propuestas y firmas a syn_salto_folios_respaldo (sin llaves foraneas ni el indice de una sola abierta), que se conserva: junta las de todas las
--    reversas. La bitacora y las autorizaciones de CORE no se tocan.
-- 2. Borra syn_salto_folios.
-- 3. Borra la fila de 0031 de syn_migracion: sin eso la version anterior no arranca (el ejecutor se detiene si falta un guion ya aplicado).
-- Se puede repetir tras un corte: antes de cada paso se comprueba en information_schema si ya se hizo.
-- Si tambien se revierten syn/0030 o anteriores, esta va primero.

DROP PROCEDURE IF EXISTS syn_reversa_0031_temporal;

DELIMITER //

CREATE PROCEDURE syn_reversa_0031_temporal()
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'syn_salto_folios') THEN
    CREATE TABLE IF NOT EXISTS syn_salto_folios_respaldo LIKE syn_salto_folios;

    -- LIKE copia el indice de una sola propuesta abierta por sucursal: con el, INSERT IGNORE perderia en silencio la abierta de una segunda reversa.
    IF EXISTS (SELECT 1 FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'syn_salto_folios_respaldo'
        AND index_name = 'uq_syn_salto_folios_abierta_sucursal') THEN
      ALTER TABLE syn_salto_folios_respaldo DROP INDEX uq_syn_salto_folios_abierta_sucursal;
    END IF;

    INSERT IGNORE INTO syn_salto_folios_respaldo (id, empresa_id, sucursal_id, enlace_id, epoca, series, total_folios, estado, solicitante_id, autorizacion_id,
        firmado_en, usado_en, operador, motivo_operador, creado_en, creado_por, actualizado_en, actualizado_por, version)
      SELECT id, empresa_id, sucursal_id, enlace_id, epoca, series, total_folios, estado, solicitante_id, autorizacion_id,
        firmado_en, usado_en, operador, motivo_operador, creado_en, creado_por, actualizado_en, actualizado_por, version FROM syn_salto_folios;

    DROP TABLE syn_salto_folios;
  END IF;

  DELETE FROM syn_migracion WHERE orden = 31;
END//

DELIMITER ;

CALL syn_reversa_0031_temporal();
DROP PROCEDURE syn_reversa_0031_temporal;
