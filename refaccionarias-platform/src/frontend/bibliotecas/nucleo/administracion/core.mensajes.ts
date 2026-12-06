/** Textos de los errores de CORE que se presentan por estado HTTP y no por la administración (P-19). */
export const MENSAJES_CORE: Readonly<Record<string, string>> = {
  'core.archivo.entidad_no_permitida': 'Ese tipo de registro no admite archivos.',
  'core.sesion.credenciales_o_acceso_no_validos': 'Credenciales o acceso no válidos.',
  'core.sesion.no_valida': 'La sesión no es válida o venció. Inicia sesión de nuevo.',
  'core.usuario.bloqueo_puesto_por_administrador':
    'Un administrador puso este bloqueo: solo se levanta con la opción de desbloqueo de la administración.',
  'core.usuario.no_bloqueado': 'El usuario no está bloqueado por intentos fallidos.',
  'core.usuario.nombre_acceso_ambiguo':
    'Hay más de un usuario con ese nombre de acceso en el servidor, y no se puede elegir uno solo.',
};
