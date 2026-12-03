-- pos/0002: motivo del corte hecho por otra persona (DEC-149; IT-045).
-- motivo: por que alguien distinto del cajero cerro su turno. Nulo cuando el corte lo hizo el propio cajero. El turno conserva a su cajero; creado_por es quien cortó.
ALTER TABLE pos_corte
  ADD COLUMN motivo VARCHAR(300) NULL AFTER observaciones;
