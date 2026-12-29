-- fin/0011: descuento por liquidacion del adeudo total (SPEC-FIN-001 seccion 15, DEC-339; IT-1245). Aditiva y sin llenado: los abonos anteriores quedan sin descuento.
-- El libro admite el tipo 'descuento', que resta saldo igual que 'abono' pero no es dinero; su reversa es una fila 'reversa' con compensa_a_id, como las demas.
-- fin_abono guarda lo otorgado. importe sigue siendo solo lo cobrado. descuento_autorizacion_id no lleva llave foranea, como reversa_autorizacion_id.
ALTER TABLE fin_abono_aplicacion
  DROP CHECK ck_fin_abono_aplicacion_tipo,
  ADD CONSTRAINT ck_fin_abono_aplicacion_tipo CHECK (tipo IN ('abono', 'devolucion', 'cancelacion', 'saldoFavor', 'reversa', 'descuento'));

ALTER TABLE fin_abono
  ADD COLUMN descuento_tipo VARCHAR(12) NULL AFTER revertido_en,
  ADD COLUMN descuento_valor DECIMAL(14,2) NULL AFTER descuento_tipo,
  ADD COLUMN descuento_importe DECIMAL(14,2) NULL AFTER descuento_valor,
  ADD COLUMN descuento_autorizacion_id BINARY(16) NULL AFTER descuento_importe,
  ADD CONSTRAINT ck_fin_abono_descuento_completo CHECK (
    (descuento_tipo IS NULL) = (descuento_valor IS NULL)
    AND (descuento_tipo IS NULL) = (descuento_importe IS NULL)
    AND (descuento_tipo IS NULL) = (descuento_autorizacion_id IS NULL)),
  ADD CONSTRAINT ck_fin_abono_descuento_tipo CHECK (descuento_tipo IS NULL OR descuento_tipo IN ('porcentaje', 'monto')),
  ADD CONSTRAINT ck_fin_abono_descuento_valor CHECK (descuento_valor IS NULL OR (descuento_valor > 0 AND (descuento_tipo <> 'porcentaje' OR descuento_valor < 100))),
  ADD CONSTRAINT ck_fin_abono_descuento_importe CHECK (descuento_importe IS NULL OR descuento_importe > 0);
