-- syn/0028: huella del equipo (ADR-018, decisiones 1, 2 y 7 - DEC-314 - enmienda de SPEC-SYN-001 §7, "Datos y reversa").
-- Solo agrega: no modifica ni borra filas. La PC puede identificarse por la huella SHA-256 de su certificado (32 bytes) en lugar de la clave
-- publica del navegador. Las PCs del metodo anterior siguen igual (huella nula). Los tipos movil y tableta son de la fase 2, no van aqui.
-- huella_vigente es una columna generada, igual que nombre_vigente (syn/0003): vale la huella mientras la PC no este revocada y NULL cuando lo
-- esta. Un indice unico admite varios NULL, asi que dos PCs no revocadas no comparten huella y una revocada libera la suya.
-- Reversa manual (fuera de esta carpeta): database/reversas/syn/0028_huella_del_equipo.reversa.sql.

ALTER TABLE syn_dispositivo
  ADD COLUMN huella BINARY(32) NULL,
  ADD COLUMN proteccion VARCHAR(10) NULL,
  ADD COLUMN huella_vigente BINARY(32) GENERATED ALWAYS AS (CASE WHEN estado = 'revocada' THEN NULL ELSE huella END) VIRTUAL;

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT uq_syn_dispositivo_huella_vigente UNIQUE (huella_vigente);

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT ck_syn_dispositivo_proteccion CHECK (proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo')),
  ADD CONSTRAINT ck_syn_dispositivo_proteccion_con_huella CHECK (huella IS NOT NULL OR proteccion IS NULL);

ALTER TABLE syn_dispositivo
  DROP CHECK ck_syn_dispositivo_clave;

ALTER TABLE syn_dispositivo
  ADD CONSTRAINT ck_syn_dispositivo_clave CHECK (
    (estado IN ('activa', 'suspendida') AND (clave_publica IS NOT NULL OR huella IS NOT NULL) AND activada_en IS NOT NULL)
    OR (estado = 'pendiente' AND clave_publica IS NULL AND huella IS NULL)
    OR estado = 'revocada');
