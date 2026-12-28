-- Reversa MANUAL de syn/0029 (tipos movil y tableta). No la ejecuta el servidor: esta fuera de database/migrations/.
-- Se usa solo junto con volver a la version anterior del programa (ver database/LEEME.md). Se corre con el cliente mysql y una cuenta con
-- permiso de crear procedimientos: mysql ... plataforma < 0029_tipos_movil_y_tableta.reversa.sql
-- Si tambien se revierte syn/0028, esta va primero.
-- 1. Se niega si hay un equipo movil o tableta sin revocar: se revoca antes desde Administracion.
-- 2. Quita los modulos de los dos tipos. Quita tambien el tipo, salvo que lo use un equipo revocado: esa fila es historial y no se borra ni se
--    cambia; el tipo queda sin modulos, asi que no admite nada.
-- 3. Borra la fila de 0029 de syn_migracion: sin eso la version anterior no arranca (el ejecutor se detiene si falta un guion ya aplicado).
-- Se puede repetir tras un corte: los cambios van en una transaccion y cada borrado admite que ya no haya nada que borrar.
-- Si se niega (paso 1) el cliente se detiene y el procedimiento temporal queda: no cambia ningun dato, y el siguiente intento lo reemplaza.

DROP PROCEDURE IF EXISTS syn_reversa_0029_temporal;

DELIMITER //

CREATE PROCEDURE syn_reversa_0029_temporal()
BEGIN
  DECLARE EXIT HANDLER FOR SQLEXCEPTION
  BEGIN
    ROLLBACK;
    RESIGNAL;
  END;

  START TRANSACTION;

  IF EXISTS (SELECT 1 FROM syn_dispositivo WHERE tipo IN ('movil', 'tableta') AND estado <> 'revocada' FOR UPDATE) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Reversa de syn/0029 negada: hay moviles o tabletas sin revocar. Revoquelos antes y repita.';
  END IF;

  DELETE m FROM syn_tipo_dispositivo_modulo m
    JOIN syn_tipo_dispositivo t ON t.id = m.tipo_id
    WHERE t.codigo IN ('movil', 'tableta');

  DELETE FROM syn_tipo_dispositivo
    WHERE codigo IN ('movil', 'tableta')
      AND codigo NOT IN (SELECT tipo FROM syn_dispositivo);

  DELETE FROM syn_migracion WHERE orden = 29;

  COMMIT;
END//

DELIMITER ;

CALL syn_reversa_0029_temporal();
DROP PROCEDURE syn_reversa_0029_temporal;
