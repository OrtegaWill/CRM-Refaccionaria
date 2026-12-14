-- core/0027: alcance del portal central (SPEC-SYN-003 §4, §7.1 y §8.5; IT-614). Solo cambia tablas de core/0024, que en la sucursal quedan vacías.
-- 1) Invitación de tipo «organizacion»: la del administrador de la organización. La primera la emite el comando del servidor «invitar-administrador»
--    (invitado_por nulo); las demás, un administrador de la organización desde el portal (invitado_por = quien invita).
-- 2) administra_organizacion: la persona administra toda su organización en el portal (todas sus empresas y sucursales). Lo pone solo la aceptación
--    de una invitación «organizacion»; nunca se concede junto con es_operador. Los demás usuarios del portal ven lo que dicen sus asignaciones de rol.
ALTER TABLE core_invitacion
  DROP CHECK ck_core_invitacion_tipo,
  ADD CONSTRAINT ck_core_invitacion_tipo CHECK (tipo IN ('operador', 'organizacion'));

ALTER TABLE core_acceso_portal
  ADD COLUMN administra_organizacion TINYINT(1) NOT NULL DEFAULT 0 AFTER es_operador,
  ADD CONSTRAINT ck_core_acceso_portal_administra_organizacion CHECK (administra_organizacion IN (0, 1) AND NOT (administra_organizacion = 1 AND es_operador = 1));
