-- fin/0004: la reversa de una carga de saldos iniciales guarda su operacion (SPEC-FIN-001 seccion 14.3 y 14.4; IT-288). Sin partidas vivas no habia fila donde
-- guardarla. La llave unica por empresa impide ademas que dos reversas de cargas completas usen el mismo operacionId (MySQL admite varios nulos). Aditiva: no
-- cambia datos existentes; las cargas revertidas antes quedan con nulo y sus partidas siguen reconociendo la repeticion.
ALTER TABLE fin_saldo_inicial_carga
  ADD COLUMN reversa_operacion_id BINARY(16) NULL AFTER reversa_autorizacion_id,
  ADD CONSTRAINT uq_fin_saldo_inicial_carga_empresa_id_reversa_operacion_id UNIQUE (empresa_id, reversa_operacion_id);
