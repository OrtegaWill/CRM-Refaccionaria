import { MENSAJES_SURTIDO } from './surtido.mensajes';

/** Errores de técnicos, bahías, asignación y actividades. */
export const MENSAJES_ACTIVIDADES: Readonly<Record<string, string>> = {
  ...MENSAJES_SURTIDO,
  'BR-TAL-003': 'La línea no está autorizada (BR-TAL-003).',
  'tal.tecnico.usuario_no_valido': 'Ese usuario no existe o está inactivo.',
  'tal.tecnico.ya_registrado': 'Ese usuario ya está registrado como técnico en la sucursal.',
  'tal.tecnico.con_trabajo_abierto':
    'El técnico tiene trabajo abierto: ciérrelo antes de desactivarlo.',
  'tal.tecnico.inactivo': 'El técnico está inactivo y no se puede asignar.',
  'tal.tecnico.con_actividad_en_curso': 'Ya tiene otro trabajo corriendo.',
  'tal.bahia.codigo_repetido': 'Ya hay una bahía con ese código en la sucursal.',
  'tal.bahia.ocupada': 'La bahía tiene órdenes asignadas: ciérrelas antes de desactivarla.',
  'tal.bahia.inactiva': 'La bahía está inactiva.',
  'tal.recepcion.sin_aceptacion':
    'Falta la aceptación del cliente o el motivo de por qué no firma.',
  'tal.asignacion.motivo_requerido': 'Escriba por qué se cambia.',
  'tal.asignacion.actividad_abierta':
    'El técnico anterior tiene un trabajo en curso o en pausa: debe terminarlo antes del cambio.',
  'tal.asignacion.requerida':
    'La orden necesita un responsable con bahía antes de comenzar el trabajo.',
  'tal.asignacion.ya_registrada': 'Esa asignación ya estaba registrada.',
  'tal.asignacion.no_retirable': 'Solo se retira a un apoyo.',
  'tal.actividad.ya_registrada': 'Ese trabajo ya estaba registrado.',
  'tal.actividad.transicion_invalida': 'El trabajo ya cambió de estado. Se volvió a leer.',
  'tal.orden.estado_no_admitido': 'La orden no admite esta operación en su estado actual.',
  'tal.actividad.tramo_traslapado': 'El tramo se encima con otro tramo del mismo técnico.',
  'tal.linea.con_trabajo_hecho':
    'La línea ya tiene trabajo terminado: no se cancela; lo hecho se cobra como se autorizó.',
  'tal.orden.trabajo_incompleto':
    'El trabajo no se puede terminar todavía: revise las condiciones pendientes.',
};
