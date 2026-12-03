-- IT-062 (SPEC-CORE-002 §5.1 y §7): un parametro puede apuntar a un registro de otro modulo. La definicion lleva una clave opaca (por
-- ejemplo inv.almacen); CORE la guarda y la devuelve sin interpretarla, y el modulo que la declara dice si el registro existe.
ALTER TABLE core_parametro_definicion
  ADD COLUMN referencia VARCHAR(40) COLLATE utf8mb4_bin NULL AFTER valor_por_omision;
