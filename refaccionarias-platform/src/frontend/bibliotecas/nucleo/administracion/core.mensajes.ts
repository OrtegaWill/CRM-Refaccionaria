/** Textos de los errores de CORE que se presentan por estado HTTP y no por la administración (P-19). */
export const MENSAJES_CORE: Readonly<Record<string, string>> = {
  'core.archivo.entidad_no_permitida': 'Ese tipo de registro no admite archivos.',
  'core.licencia.no_valida':
    'El archivo de licencia no es válido. La licencia instalada no cambió.',
  'core.licencia.modulo_no_contratado':
    'Este módulo no está incluido en la licencia de esta instalación. Avise a un administrador.',
  'core.licencia.numero_anterior':
    'El archivo no sustituye a la licencia instalada: el número solo sube. La instalada no cambió.',
  'core.ruta.no_existe':
    'El servidor no reconoce esa dirección. Actualice la página e inténtelo de nuevo.',
  'core.sesion.credenciales_o_acceso_no_validos': 'Credenciales o acceso no válidos.',
  'core.sesion.no_valida': 'La sesión no es válida o venció. Inicie sesión de nuevo.',
  'core.sesion.sin_contexto':
    'La sesión ya no tiene una empresa o sucursal válida. Inicie sesión de nuevo.',
  'core.usuario.bloqueo_puesto_por_administrador':
    'Un administrador puso este bloqueo: solo se levanta con la opción de desbloqueo de la administración.',
  'core.usuario.no_bloqueado': 'El usuario no está bloqueado por intentos fallidos.',
  'core.usuario.nombre_acceso_ambiguo':
    'Hay más de un usuario con ese nombre de acceso en el servidor, y no se puede elegir uno solo.',
};
