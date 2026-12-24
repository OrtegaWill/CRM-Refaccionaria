-- Reversa MANUAL de syn/0028 (huella del equipo). No la ejecuta el servidor: esta fuera de database/migrations/.
-- Se usa solo junto con volver a la version anterior del programa (ver database/LEEME.md). Se corre con el cliente mysql y una cuenta con
-- permiso de cambiar el esquema: mysql ... plataforma < 0028_huella_del_equipo.reversa.sql
-- 1. Se niega si hay una PC activa o suspendida con huella, con o sin clave publica (con clave reviviria la llave del navegador, que pudo estar
--    revocada): se revoca antes desde Administracion.
-- 2. Copia las huellas a syn_dispositivo_huella_respaldo (llave primaria: una fila por PC, no se duplica), que se conserva.
-- 3. Quita el indice, las columnas y los CHECK nuevos y restaura el CHECK original.
-- Se puede repetir tras un corte: antes de cada ALTER se comprueba en information_schema si ya se hizo.
-- Si se niega (paso 1) el cliente se detiene y el procedimiento temporal queda: no cambia ningun dato ni el esquema, y el siguiente intento lo reemplaza.
-- 4. Borra la fila de 0028 de syn_migracion: sin eso la version anterior no arranca (el ejecutor se detiene si falta un guion ya aplicado).

DROP PROCEDURE IF EXISTS syn_reversa_0028_temporal;

DELIMITER //

CREATE PROCEDURE syn_reversa_0028_temporal()
BEGIN
  DECLARE v_huella INT DEFAULT 0;
  DECLARE v_ambas INT DEFAULT 0;

  SELECT COUNT(*) INTO v_huella FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND column_name = 'huella';
  SELECT COUNT(*) INTO v_ambas FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND column_name IN ('huella', 'proteccion');

  IF v_huella > 0 THEN
    IF EXISTS (SELECT 1 FROM syn_dispositivo WHERE estado IN ('activa', 'suspendida') AND huella IS NOT NULL) THEN
      SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Reversa de syn/0028 negada: hay PCs activas o suspendidas con huella. Revoquelas antes y repita.';
    END IF;
  END IF;

  -- El respaldo lee las dos columnas: solo corre mientras existen las dos (si el corte cayo entre DROP proteccion y DROP huella, ya se hizo antes).
  IF v_ambas = 2 THEN
    CREATE TABLE IF NOT EXISTS syn_dispositivo_huella_respaldo (
      id BINARY(16) NOT NULL,
      huella BINARY(32) NOT NULL,
      proteccion VARCHAR(10) NULL,
      copiado_en DATETIME(3) NOT NULL,
      PRIMARY KEY (id)
    ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

    INSERT INTO syn_dispositivo_huella_respaldo (id, huella, proteccion, copiado_en)
      SELECT id, huella, proteccion, UTC_TIMESTAMP(3) FROM syn_dispositivo WHERE huella IS NOT NULL
      ON DUPLICATE KEY UPDATE huella = VALUES(huella), proteccion = VALUES(proteccion), copiado_en = VALUES(copiado_en);
  END IF;

  IF EXISTS (SELECT 1 FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND constraint_name = 'ck_syn_dispositivo_proteccion_con_huella') THEN
    ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion_con_huella;
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND constraint_name = 'ck_syn_dispositivo_proteccion') THEN
    ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion;
  END IF;
  -- El CHECK de la clave solo se cambia si sigue siendo el de 0028 (el que menciona la huella).
  IF EXISTS (SELECT 1 FROM information_schema.check_constraints WHERE constraint_schema = DATABASE() AND constraint_name = 'ck_syn_dispositivo_clave' AND check_clause LIKE '%huella%') THEN
    ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_clave;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND constraint_name = 'ck_syn_dispositivo_clave') THEN
    ALTER TABLE syn_dispositivo ADD CONSTRAINT ck_syn_dispositivo_clave CHECK (
      (estado IN ('activa', 'suspendida') AND clave_publica IS NOT NULL AND activada_en IS NOT NULL)
      OR (estado = 'pendiente' AND clave_publica IS NULL)
      OR estado = 'revocada');
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND index_name = 'uq_syn_dispositivo_huella_vigente') THEN
    ALTER TABLE syn_dispositivo DROP INDEX uq_syn_dispositivo_huella_vigente;
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND column_name = 'huella_vigente') THEN
    ALTER TABLE syn_dispositivo DROP COLUMN huella_vigente;
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND column_name = 'proteccion') THEN
    ALTER TABLE syn_dispositivo DROP COLUMN proteccion;
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND column_name = 'huella') THEN
    ALTER TABLE syn_dispositivo DROP COLUMN huella;
  END IF;

  DELETE FROM syn_migracion WHERE orden = 28;
END//

DELIMITER ;

CALL syn_reversa_0028_temporal();
DROP PROCEDURE syn_reversa_0028_temporal;
