-- syn/0025 (IT-691; SPEC-SYN-002 §10, DEC-280): la sucursal ejecuta las ordenes del central por orden de emision, no por la hora en que las recibio
-- (todas las de un latido llegan con la misma recibida_en). emitida_en es la hora de creacion de la orden en el central (creado_en de syn_orden),
-- que viaja como emitidaEn; queda nula en las ordenes recibidas antes de esta migracion y en las de un central anterior, que se ordenan por
-- recibida_en (COALESCE(emitida_en, recibida_en), id).
ALTER TABLE syn_orden_recibida
  ADD COLUMN emitida_en DATETIME(3) NULL AFTER vence_en;
