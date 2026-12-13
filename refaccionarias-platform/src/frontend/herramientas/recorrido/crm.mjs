// RECORRIDO DE SEGUIMIENTO (IT-078; SPEC-CRM-001 §6.1, iteración 4): lo que se comprueba del lado del servidor tras el guion
// del navegador (`navegador/crm.mjs`). Vendedor, supervisor y dirección son COPIAS de los roles de origen del servidor.
import { randomUUID } from 'node:crypto';
import { DATOS, usuarioConOrigen } from './sembrar.mjs';
import { comprueba, igual, limpieza, sql, todo } from './comun.mjs';

/** Textos inventados e inconfundibles: no deben aparecer en la bitácora (NFR-PRO-01). */
export const TEXTOS = {
  resumen: 'Pidio zafiroturquesa en la llamada de prueba',
  tareaDeHoy: 'Confirmar guindaceleste con compras',
  resultado: 'Quedo resuelto marfilnaranja de prueba',
  vencida: 'Enviar ficha lilaocre pendiente',
  corregida: 'Enviar ficha lilaocre y plano',
};
const CONTACTO = 'Compras Ficticias';
const SUPERVISOR = 'Supervisor de seguimiento';
const VENDEDOR = 'Vendedor de seguimiento';

const masDias = (fecha, n) => {
  const d = new Date(`${fecha}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
};

export async function preparar(c, s) {
  const t = s.admin;
  const vendedor = await usuarioConOrigen(c, s, 'Vendedor', 'vendedorcrm', VENDEDOR);
  const supervisor = await usuarioConOrigen(c, s, 'Supervisor', 'supervisorcrm', SUPERVISOR);
  const direccion = await usuarioConOrigen(
    c,
    s,
    'Dirección (consulta)',
    'direccioncrm',
    'Dirección de seguimiento',
  );
  await c.exigir([201], 'POST', `/ter/terceros/${s.cliente.id}/contactos`, {
    token: t,
    cuerpo: { nombre: CONTACTO, correo: 'compras@ejemplo.invalid' },
  });
  // Otro recorrido pudo cambiar el precio de lista: se repone el de la siembra antes de cotizar.
  await c.llamar('POST', '/cat/precios', {
    token: t,
    cuerpo: { conceptoId: s.producto.id, listaPrecioId: s.listaId, importe: DATOS.precioConIva },
  });
  // Vence mañana: está «por vencer» (crm.recordatorio_dias = 1). Este recorrido va al final y no hace falta reponerlo; si otro
  // ya definió la vigencia de la empresa, se edita sobre su versión.
  const parametros = await c.exigir([200], 'GET', '/core/parametros?modulo=ven', { token: t });
  const vigencia = (parametros.datos ?? parametros)
    .find((x) => x.codigo === 'ven.cotizacion_vigencia_dias')
    ?.valores?.find((x) => x.nivel === 'empresa');
  await c.exigir([200], 'PUT', '/core/parametros/ven.cotizacion_vigencia_dias', {
    token: t,
    cuerpo: { nivel: 'empresa', valor: '1', ...(vigencia ? { version: vigencia.version } : {}) },
  });
  const sesion = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  const cotizacion = await c.exigir([201], 'POST', '/ven/cotizaciones', {
    token: sesion,
    cuerpo: {
      cotizacionId: randomUUID(),
      clienteId: s.cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: s.producto.id, cantidad: 2 }],
      totalEsperado: 2 * DATOS.precioConIva,
    },
  });
  const hoy = (await c.exigir([200], 'GET', '/crm/pendientes', { token: sesion })).fecha;
  const vencida = await c.exigir([201], 'POST', '/crm/tareas', {
    token: sesion,
    cuerpo: { terceroId: s.cliente.id, asunto: TEXTOS.vencida, fechaCompromiso: hoy },
  });
  // La API no admite una fecha pasada: se le pone en la base, como la cotización vencida del recorrido de cotizaciones.
  sql(
    `UPDATE crm_tarea SET fecha_compromiso = '${masDias(hoy, -3)}' WHERE id = UUID_TO_BIN('${vencida.id}')`,
  );
  // Otros recorridos pueden haber dejado cotizaciones cerradas en el mes: se toma lo que el servidor informa antes del guion (CRM no
  // cierra ninguna). El mes es el de la «hoy» de la sucursal, el mismo en que abre la pantalla.
  const [anio, mes] = hoy.split('-').map(Number);
  const periodo = `desde=${hoy.slice(0, 8)}01&hasta=${new Date(Date.UTC(anio, mes, 0)).toISOString().slice(0, 10)}`;
  const jefe = (await c.iniciarSesion(supervisor.acceso, supervisor.contrasena)).token;
  const cierresAntes = (
    await c.exigir([200], 'GET', `/crm/indicadores?${periodo}`, { token: jefe })
  ).documentos;
  const cerradasEnLaBase = sql(
    `SELECT COUNT(*) FROM ven_cotizacion WHERE estado <> 'abierta' OR vigente_hasta < '${hoy}'`,
  )[0][0];
  return {
    periodo,
    cierresAntes,
    cerradasEnLaBase,
    vendedor,
    supervisor,
    direccion,
    nombres: { supervisor: SUPERVISOR, vendedor: VENDEDOR, contacto: CONTACTO },
    textos: TEXTOS,
    cliente: s.cliente.nombre,
    clienteId: s.cliente.id,
    cotizacion: { id: cotizacion.id, folio: cotizacion.folio },
    vencidaId: vencida.id,
    hoy,
    admin: { token: t, terminal: c.tokenTerminal },
  };
}

export async function comprobar({ c, v, extra }) {
  const D = v.datos;
  const T = TEXTOS;

  // 1. Lo que la pantalla mostró.
  comprueba(
    'Vendedor, inicio: «Mis pendientes» con 1 vencida, 0 para hoy y la cotización por vencer',
    D.inicio?.vencidas === '1' &&
      D.inicio?.hoy === '0' &&
      /por vencer: 1/.test(D.inicio?.documento),
    todo(D.inicio),
  );
  igual('Vendedor, menú al entrar', D.inicio?.menu, 'Seguimiento, 1 pendiente');
  comprueba(
    'La cotización por vencer sale «Sin seguimiento» (AC-CRM-02)',
    /Por vencer/.test(D.filaAntes ?? '') && /Sin seguimiento/.test(D.filaAntes ?? ''),
    D.filaAntes,
  );
  comprueba(
    'El corte de red al registrar ocurrió y la pantalla congela lo escrito',
    D.corte?.cortado === true && /No sabemos si el registro se guardó/.test(D.corte.texto ?? ''),
    todo(D.corte),
  );
  comprueba(
    'Tras registrar, la fila muestra la llamada y la tarea abierta, y sigue en la lista',
    /Llamada/.test(D.filaDespues ?? '') && D.filaDespues?.includes(T.tareaDeHoy),
    D.filaDespues,
  );
  igual('Vendedor, menú con la tarea de hoy', D.menuConTarea, 'Seguimiento, 2 pendientes');
  comprueba(
    '«Abrir cotización» abre su detalle y ofrece «Registrar seguimiento»',
    D.abierta?.folio === extra.cotizacion.folio && D.abierta?.seguimiento === true,
    todo(D.abierta),
  );
  comprueba(
    'La ficha del cliente muestra la interacción con su contacto y documento',
    D.ficha?.includes(T.resumen) &&
      D.ficha?.includes(extra.nombres.contacto) &&
      D.ficha?.includes(extra.cotizacion.folio),
    D.ficha,
  );
  igual('Vendedor, menú tras cerrar la tarea de hoy', D.menuTrasCerrar, 'Seguimiento, 1 pendiente');
  comprueba(
    'La tarea cerrada se lee en «Cerradas»',
    D.cerradas?.includes(T.tareaDeHoy),
    D.cerradas,
  );
  igual(
    'Vendedor: subsecciones',
    D.subVendedor,
    'Mis tareas,Cotizaciones,Prospectos,Oportunidades,Embudo,Segmentos',
  );
  comprueba(
    'Supervisor: el inicio dice cuántas vencidas tiene el equipo',
    /El equipo tiene 1 vencidas/.test(D.inicioSupervisor ?? ''),
    D.inicioSupervisor,
  );
  igual(
    'Supervisor: subsecciones',
    D.subSupervisor,
    'Mis tareas,Cotizaciones,Prospectos,Oportunidades,Embudo,Segmentos,Equipo,Indicadores',
  );
  comprueba(
    'Otra sesión corrigió la tarea: 409, se dice qué cambió y lo elegido se conserva',
    /El asunto ahora es/.test(D.conflicto?.aviso ?? '') &&
      D.conflicto?.elegido?.includes(extra.nombres.supervisor),
    todo(D.conflicto),
  );
  comprueba(
    'Tras reasignar, la tarea queda a nombre del supervisor en «Equipo»',
    D.equipoTrasReasignar?.includes(extra.nombres.supervisor),
    D.equipoTrasReasignar,
  );
  comprueba(
    'Supervisor: ve la cotización del vendedor con su seguimiento',
    D.cotizacionSupervisor?.includes(extra.cotizacion.folio) &&
      /Llamada/.test(D.cotizacionSupervisor),
    D.cotizacionSupervisor,
  );
  comprueba(
    'Supervisor: indicadores con 1 tarea vencida de 1 abierta',
    /1 ?De 1 abiertas/.test(D.indicadores ?? ''),
    D.indicadores,
  );
  comprueba(
    'El servidor informa los cierres de cotizaciones antes del guion',
    extra.cierresAntes.length > 0,
    todo(extra.cierresAntes),
  );
  // Sin cotizaciones cerradas por nadie (este recorrido solo), la del vendedor sigue abierta y no cuenta.
  if (extra.cerradasEnLaBase === '0')
    comprueba(
      'Sin cotizaciones cerradas en la base, el servidor informa «sin cierres»',
      extra.cierresAntes.every((d) => d.conversion === null && d.cerradas === 0),
      todo(extra.cierresAntes),
    );
  igual(
    'Supervisor: la conversión en pantalla es la que el servidor informaba antes del guion',
    todo(D.conversion),
    todo(
      extra.cierresAntes.map((d) => [
        d.titulo,
        d.conversion === null ? 'Sin cierres' : `${d.conversion} %`,
        `${d.convertidas} convertidas, ${d.vencidas} vencidas, ${d.perdidas} perdidas.`,
      ]),
    ),
  );
  comprueba(
    'Supervisor: un periodo sin cierres dice «Sin cierres», no un cero',
    D.conversionSinCierres?.length === extra.cierresAntes.length &&
      D.conversionSinCierres.every(
        (d) => d[1] === 'Sin cierres' && d[2] === '0 convertidas, 0 vencidas, 0 perdidas.',
      ),
    todo(D.conversionSinCierres),
  );
  igual(
    'Dirección: subsecciones (sin cotizaciones)',
    D.subDireccion,
    'Mis tareas,Embudo,Equipo,Indicadores',
  );
  comprueba(
    'Dirección: ve la tarea del equipo y no tiene ninguna acción de escribir',
    D.direccion?.equipo?.includes(T.corregida) &&
      D.direccion?.nuevaTarea === 0 &&
      D.direccion?.acciones === 0,
    todo(D.direccion),
  );

  // 2. La base y la API.
  const inter = sql(
    `SELECT tipo, resumen, relacionado_folio, contacto_id IS NOT NULL FROM crm_interaccion WHERE tercero_id = UUID_TO_BIN('${extra.clienteId}')`,
  );
  igual('Una sola interacción pese al corte de red (sin duplicar)', inter.length, 1);
  igual('La interacción', inter[0]?.join('|'), `llamada|${T.resumen}|${extra.cotizacion.folio}|1`);
  const tareas = sql(
    `SELECT t.asunto, t.estado, IFNULL(t.resultado,''), u.nombre, t.version FROM crm_tarea t JOIN core_usuario u ON u.id = t.responsable_id WHERE t.tercero_id = UUID_TO_BIN('${extra.clienteId}') ORDER BY t.asunto`,
  );
  igual('Dos tareas (sin duplicados)', tareas.length, 2);
  const por = Object.fromEntries(tareas.map((f) => [f[0], f]));
  igual(
    'La tarea de hoy quedó cerrada con su resultado',
    por[T.tareaDeHoy]?.slice(1, 4).join('|'),
    `cerrada|${T.resultado}|${extra.nombres.vendedor}`,
  );
  igual(
    'La vencida: abierta, con la corrección ajena y reasignada al supervisor',
    por[T.corregida]?.slice(1, 4).join('|'),
    `abierta||${extra.nombres.supervisor}`,
  );
  igual('Su versión: alta, corrección ajena y reasignación', por[T.corregida]?.[4], '3');
  const enBitacora = sql(
    `SELECT COUNT(*) FROM core_bitacora WHERE CONCAT_WS(' ', CAST(valores_anteriores AS CHAR), CAST(valores_nuevos AS CHAR)) REGEXP 'zafiroturquesa|guindaceleste|marfilnaranja|lilaocre'`,
  );
  igual('Ningún texto capturado llega a la bitácora', enBitacora[0]?.[0], '0');
  igual(
    'La cotización sigue abierta: CRM no la cambia (BR-CRM-004)',
    sql(
      `SELECT estado FROM ven_cotizacion WHERE id = UUID_TO_BIN('${extra.cotizacion.id}')`,
    )[0]?.[0],
    'abierta',
  );
  const dir = (await c.iniciarSesion(extra.direccion.acceso, extra.direccion.contrasena)).token;
  const niega = await c.llamar('POST', '/crm/tareas', {
    token: dir,
    cuerpo: { terceroId: extra.clienteId, asunto: 'No debe', fechaCompromiso: extra.hoy },
  });
  igual('Dirección no escribe (403)', niega.estado, 403);
  const jefe = (await c.iniciarSesion(extra.supervisor.acceso, extra.supervisor.contrasena)).token;
  const despues = await c.llamar('GET', `/crm/indicadores?${extra.periodo}`, { token: jefe });
  igual(
    'El seguimiento no cambia los cierres de cotizaciones (BR-CRM-004)',
    todo(despues.cuerpo?.documentos),
    todo(extra.cierresAntes),
  );
  const ven = (await c.iniciarSesion(extra.vendedor.acceso, extra.vendedor.contrasena)).token;
  const equipo = await c.llamar('GET', '/crm/tareas?alcance=equipo', { token: ven });
  igual('El vendedor no ve el equipo (403)', equipo.estado, 403);

  limpieza(v, 'Seguimiento');
}
