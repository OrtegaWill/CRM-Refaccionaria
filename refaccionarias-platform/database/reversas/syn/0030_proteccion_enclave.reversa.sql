-- Reversa MANUAL de syn/0030 (valor 'enclave' de proteccion). No la ejecuta el servidor: esta fuera de database/migrations/.
-- Se usa solo junto con volver a la version anterior del programa (ver database/LEEME.md). Se corre con el cliente mysql y una cuenta con
-- permiso de cambiar el esquema: mysql ... plataforma < 0030_proteccion_enclave.reversa.sql
-- Si tambien se revierten syn/0029 o syn/0028, esta va primero.
-- 1. Se niega si hay un equipo con proteccion 'enclave' sin revocar: se revoca antes desde Administracion.
-- 2. Copia la proteccion de los revocados con 'enclave' a syn_dispositivo_proteccion_respaldo (llave primaria: una fila por equipo, no se
--    duplica), que se conserva, y les deja la proteccion en NULL: el CHECK anterior no admite 'enclave'. Nada mas de esas filas cambia.
-- 3. Restaura el CHECK anterior (sin 'enclave').
-- 4. Borra la fila de 0030 de syn_migracion: sin eso la version anterior no arranca (el ejecutor se detiene si falta un guion ya aplicado).
-- Se puede repetir tras un corte: antes de cada ALTER se comprueba en information_schema si ya se hizo.
-- Si se niega (paso 1) el cliente se detiene y el procedimiento temporal queda: no cambia ningun dato ni el esquema, y el siguiente intento lo reemplaza.

DROP PROCEDURE IF EXISTS syn_reversa_0030_temporal;

DELIMITER //

CREATE PROCEDURE syn_reversa_0030_temporal()
BEGIN
  IF EXISTS (SELECT 1 FROM syn_dispositivo WHERE proteccion = 'enclave' AND estado <> 'revocada') THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Reversa de syn/0030 negada: hay equipos con proteccion enclave sin revocar. Revoquelos antes y repita.';
  END IF;

  CREATE TABLE IF NOT EXISTS syn_dispositivo_proteccion_respaldo (
    id BINARY(16) NOT NULL,
    proteccion VARCHAR(10) NOT NULL,
    copiado_en DATETIME(3) NOT NULL,
    PRIMARY KEY (id)
  ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

  INSERT INTO syn_dispositivo_proteccion_respaldo (id, proteccion, copiado_en)
    SELECT id, proteccion, UTC_TIMESTAMP(3) FROM syn_dispositivo WHERE proteccion = 'enclave'
    ON DUPLICATE KEY UPDATE proteccion = VALUES(proteccion), copiado_en = VALUES(copiado_en);

  UPDATE syn_dispositivo SET proteccion = NULL WHERE proteccion = 'enclave';

  IF EXISTS (SELECT 1 FROM information_schema.check_constraints WHERE constraint_schema = DATABASE() AND constraint_name = 'ck_syn_dispositivo_proteccion' AND check_clause LIKE '%enclave%') THEN
    ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' AND constraint_name = 'ck_syn_dispositivo_proteccion') THEN
    ALTER TABLE syn_dispositivo ADD CONSTRAINT ck_syn_dispositivo_proteccion CHECK (proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo'));
  END IF;

  DELETE FROM syn_migracion WHERE orden = 30;
END//

DELIMITER ;

CALL syn_reversa_0030_temporal();
DROP PROCEDURE syn_reversa_0030_temporal;
