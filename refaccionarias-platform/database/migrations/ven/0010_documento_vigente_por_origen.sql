-- ven/0010: un solo documento vigente por origen y clase (SPEC-TAL-004 T1; BR-TAL-012; SPEC-VEN-003 §5.1, «Documento por cuenta de otro modulo»; IT-086).
-- origen_vigente vale origen_id solo en un documento confirmado de otro modulo; las conversiones de cotizacion (origen 'ven.cotizacion') y los cancelados quedan en NULL,
-- que la llave unica no compara: una cotizacion se convierte en varias ventas y un documento cancelado deja volver a crear el de su origen.
ALTER TABLE ven_documento
  ADD COLUMN origen_vigente BINARY(16) GENERATED ALWAYS AS (
    CASE WHEN origen_tipo IS NOT NULL AND origen_tipo <> 'ven.cotizacion' AND estado = 'confirmado' THEN origen_id ELSE NULL END) STORED,
  ADD UNIQUE INDEX uq_ven_documento_origen_vigente (empresa_id, sucursal_id, origen_tipo, origen_vigente, clase);
