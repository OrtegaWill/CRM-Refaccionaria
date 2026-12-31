// RECORRIDO DE INVENTARIOS (IT-1229; SPEC-INV-002 §6 puntos 1 a 4 y §7; DEC-195, DEC-226; BR-INV-001 y BR-INV-002): lo que se prepara por la API y
// lo que se comprueba tras el guion del navegador (`navegador/inventarios.mjs`). TODO es inventado y entero. El guion lee la API con el
// administrador (solo lectura) después de cada paso y lo deja en `observado.datos.pasos`; aquí se compara con la cuenta propia.
//
// Cuenta del guion (P1 y P2 en los almacenes A y B; en tránsito cuenta en el destino):
//   inicio            P1: A 10        P2: A 6
//   (a) conteo        P1 contado 9 (−1) y P2 contado 6 (sin diferencia): un ajuste con una línea; A 9
//   (b) ajuste        +2 de P1 con motivo, lo autoriza otra persona: A 11
//   (c) traspaso      3 de P1 de A a B: al enviar A 8 y 3 en tránsito en B; recibir 2 (B 2, tránsito 1); de más (sin cambios); recibir 1 (B 3, tránsito 0)
//   (d) resurtido     P1 en B (mínimo 2, reorden 4, máximo 12): sugerida = 12 − disponible − en tránsito, tras enviar y al final
//   (e) kardex        P1 en A: entrada inicial, ajuste del conteo, ajuste manual, salida del traspaso; en B: dos entradas del traspaso
import { usuarioConOrigen } from './sembrar.mjs';
import { comprueba, igual, limpieza, todo } from './comun.mjs';

/** Los números del guion (piezas enteras). El navegador los recibe en `siembra.json`. */
export const CUENTA = {
  inicial: { P1: 10, P2: 6 },
  contado: { P1: 9, P2: 6 },
  ajuste: 2,
  traspaso: 3,
  recibe: [2, 1],
  // Lo que se intenta recibir cuando solo falta 1: lo que viaja al servidor (la pantalla sola no deja pedirlo).
  deMas: 2,
  umbral: { minimo: 2, puntoReorden: 4, maximo: 12 },
};
const PRODUCTOS = {
  P1: { codigo: 'INV-REC-01', nombre: 'Filtro de aceite del recorrido', costo: 50 },
  P2: { codigo: 'INV-REC-02', nombre: 'Bujía del recorrido', costo: 30 },
};
const ALMACENES = {
  A: { clave: 'RA', nombre: 'Almacén A del recorrido' },
  B: { clave: 'RB', nombre: 'Almacén B del recorrido' },
};
const MOTIVO = {
  clave: 'DIF',
  descripcion: 'Diferencia encontrada en revisión',
  tipo: 'inventario',
};

/** Lo que la pantalla dice para cada rechazo del servidor (`bibliotecas/nucleo/inventarios/inventarios.mensajes.ts`). */
export const MENSAJES = {
  'inv.conteo.autorizacion_del_contador':
    'Quien contó no puede autorizar las diferencias de su propio conteo.',
  'inv.traspaso.recibido_mayor_enviado': 'Lo recibido más lo dañado no puede exceder lo enviado.',
};

/** Los pasos que el guion lee de la API, en orden. */
export const PASOS = [
  'inicio',
  'a-cerrado',
  'a-rechazo',
  'a-autorizado',
  'b-solicitado',
  'b-autorizado',
  'c-autorizado',
  'c-enviado',
  'c-recibido-2',
  'c-de-mas',
  'c-recibido-1',
  'd-resurtido',
  'e-kardex',
];
const CAMPOS = ['existencia', 'disponible', 'enTransito'];

/** Existencia, disponible y en tránsito esperados de cada producto en cada almacén, paso por paso. Sin reservas: disponible = existencia. */
export function cuentaDelGuion(k = CUENTA) {
  let a1 = k.inicial.P1;
  let a2 = k.inicial.P2;
  let b1 = 0;
  let t1 = 0;
  const saldo = (existencia, enTransito = 0) => ({
    existencia,
    disponible: existencia,
    enTransito,
  });
  const foto = () => ({
    'P1.A': saldo(a1),
    'P1.B': saldo(b1, t1),
    'P2.A': saldo(a2),
    'P2.B': saldo(0),
  });
  const e = {};
  e['inicio'] = foto();
  e['a-cerrado'] = foto();
  e['a-rechazo'] = foto();
  a1 += k.contado.P1 - k.inicial.P1;
  a2 += k.contado.P2 - k.inicial.P2;
  e['a-autorizado'] = foto();
  e['b-solicitado'] = foto();
  a1 += k.ajuste;
  e['b-autorizado'] = foto();
  e['c-autorizado'] = foto();
  a1 -= k.traspaso;
  t1 += k.traspaso;
  e['c-enviado'] = foto();
  b1 += k.recibe[0];
  t1 -= k.recibe[0];
  e['c-recibido-2'] = foto();
  e['c-de-mas'] = foto();
  b1 += k.recibe[1];
  t1 -= k.recibe[1];
  e['c-recibido-1'] = foto();
  e['d-resurtido'] = foto();
  e['e-kardex'] = foto();
  return e;
}

/** SPEC-INV-002 §6.4: máximo − disponible − en tránsito, nunca menor que cero. */
export const sugeridaEsperada = (maximo, disponible, enTransito) =>
  Math.max(0, maximo - disponible - enTransito);

/** Los movimientos de un tipo cuyo origen es el documento dado (tipo de origen e identificador). */
export const contarDelOrigen = (movimientos, tipo, origenTipo, origenId) =>
  (movimientos ?? []).filter(
    (m) => m.tipo === tipo && m.origenTipo === origenTipo && m.origenId === origenId,
  ).length;

/** Lo que la API dice en un paso: saldos, movimientos y documentos. Dos pasos con la misma firma no cambiaron nada. */
const firma = (x) =>
  JSON.stringify({ saldos: x?.saldos, movimientos: x?.movimientos, documentos: x?.documentos });

/** «−1», «12.00», «3 pzas» → número; sin cifra, NaN (la comparación falla). */
const numero = (t) => {
  const x = String(t ?? '')
    .replace(/−/g, '-')
    .replace(/[^\d.-]/g, '');
  return x === '' || x === '-' ? NaN : Number(x);
};

export async function preparar(c, s, { estado }) {
  const t = s.admin;
  const base = { admin: t, empresaId: s.empresaId };
  // Con copias de los roles de origen (IT-053). El almacenista cuenta, solicita y recibe; además se le da `inv.ajuste.autorizar` (que su
  // rol de origen no trae) para que la pantalla le ofrezca «Autorizar diferencias» y sea el SERVIDOR quien diga que quien contó no
  // autoriza (§7). Autoriza la copia del Gerente de sucursal: ajustes sin límite (no pide 428) y traspasos.
  const almacenista = await usuarioConOrigen(
    c,
    base,
    'Almacenista',
    'almacen1',
    'Almacenista de prueba',
  );
  const extraAlmacenista = await c.exigir([201], 'POST', '/core/roles', {
    token: t,
    cuerpo: {
      nombre: 'Autorizar ajustes del recorrido de inventarios',
      permisos: [{ permiso: 'inv.ajuste.autorizar', limite: null }],
    },
  });
  await c.exigir([201], 'POST', `/core/usuarios/${almacenista.id}/asignaciones`, {
    token: t,
    cuerpo: { rolId: extraAlmacenista.id, tipoAlcance: 'empresa', alcanceId: s.empresaId },
  });
  const supervisor = await usuarioConOrigen(
    c,
    base,
    'Gerente de sucursal',
    'supinv1',
    'Supervisor de inventario de prueba',
  );

  const almacenes = {};
  for (const [k, a] of Object.entries(ALMACENES)) {
    const alta = await c.exigir([201], 'POST', '/inv/almacenes', {
      token: t,
      cuerpo: { clave: a.clave, nombre: a.nombre, tipo: 'vendible' },
    });
    almacenes[k] = { id: alta.id, etiqueta: `${a.clave} · ${a.nombre}` };
  }
  const motivo = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: MOTIVO,
  });

  const productos = {};
  for (const [k, p] of Object.entries(PRODUCTOS)) {
    const alta = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: p.nombre,
        unidadMedidaId: s.unidadId,
        impuestoIds: [s.ivaId],
      },
    });
    await c.exigir([201], 'POST', '/inv/movimientos', {
      token: t,
      cuerpo: {
        tipo: 'entrada_ajuste',
        conceptoId: alta.id,
        almacenId: almacenes.A.id,
        cantidad: CUENTA.inicial[k],
        costoUnitario: p.costo,
        motivoId: s.motivoInvId,
        observaciones: 'Existencia inicial del recorrido de inventarios',
      },
    });
    productos[k] = { id: alta.id, codigo: p.codigo, nombre: p.nombre };
  }
  // Mínimo, punto de reorden y máximo de P1 en B, el destino del traspaso: así su en tránsito pesa en la sugerencia.
  await c.exigir([200, 201], 'PUT', '/inv/productos-almacen', {
    token: t,
    cuerpo: { conceptoId: productos.P1.id, almacenId: almacenes.B.id, ...CUENTA.umbral },
  });

  return {
    tokenTerminal: estado.tokenTerminal,
    admin: { acceso: 'admin', contrasena: s.claveAdmin },
    almacenista,
    supervisor,
    almacenes,
    productos,
    motivo: { id: motivo.id, descripcion: MOTIVO.descripcion },
    cuenta: CUENTA,
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos ?? {};
  const t = s.admin;
  const K = extra.cuenta ?? CUENTA;
  const E = cuentaDelGuion(K);
  const pasos = D.pasos ?? [];
  const P = (nombre) => pasos.find((x) => x.paso === nombre);
  comprueba(
    'Cuenta del guion: existencia, disponible y en tránsito esperados por paso',
    true,
    todo(E),
  );

  // AC-1229-1: después de cada paso, la API da lo que dice la cuenta.
  for (const paso of PASOS) {
    const x = P(paso);
    comprueba(
      `Paso «${paso}» leído de la API por el guion`,
      Boolean(x),
      todo(pasos.map((p) => p.paso)),
    );
    for (const [clave, esperado] of Object.entries(E[paso]))
      for (const campo of CAMPOS)
        igual(`AC-1229-1 ${paso}: ${clave} ${campo}`, x?.saldos?.[clave]?.[campo], esperado[campo]);
  }

  // (a) Captura ciega.
  const ciego = D.ciego ?? {};
  comprueba(
    '(a) Conteo abierto: la tabla no muestra existencia, movimientos ni diferencia',
    (ciego.encabezados ?? []).length === 3 &&
      !/Existencia|Movimientos|Diferencia/.test((ciego.encabezados ?? []).join('|')),
    todo(ciego.encabezados),
  );
  comprueba(
    '(a) Conteo abierto: antes de capturar, todo dice «Sin contar»',
    (ciego.contados ?? []).length === 2 && ciego.contados.every((x) => /Sin contar/.test(x)),
    todo(ciego.contados),
  );
  comprueba(
    '(a) Conteo abierto: tras capturar sigue sin columnas de existencia',
    (ciego.encabezadosTrasCapturar ?? []).length === 3 &&
      !/Existencia|Diferencia/.test((ciego.encabezadosTrasCapturar ?? []).join('|')),
    todo(ciego.encabezadosTrasCapturar),
  );
  comprueba(
    '(a) La pantalla avisa que el conteo es a ciegas',
    /a ciegas/.test(ciego.aviso ?? ''),
    ciego.aviso,
  );
  comprueba(
    '(a) La API tampoco manda existencia, movimientos ni diferencia al almacenista mientras está abierto',
    ciego.apiConExistencia === false,
    todo(ciego.apiConExistencia),
  );
  igual(
    '(a) Diferencia en pantalla de P1 al cerrar',
    numero(D.diferencias?.P1),
    K.contado.P1 - K.inicial.P1,
  );
  igual(
    '(a) Diferencia en pantalla de P2 al cerrar',
    numero(D.diferencias?.P2),
    K.contado.P2 - K.inicial.P2,
  );

  // AC-1229-2: el conteo, exactamente un ajuste con folio y origen en el conteo.
  const fin = P('e-kardex') ?? {};
  const movA = fin.movimientos?.['P1.A'] ?? [];
  const movB = fin.movimientos?.['P1.B'] ?? [];
  const conteo = await c.exigir([200], 'GET', `/inv/conteos/${D.conteo?.id}?pagina=1&tamano=50`, {
    token: t,
  });
  igual('(a) Estado final del conteo', conteo.estado, 'autorizado');
  igual(
    '(a) Autorizó el supervisor, no quien contó',
    conteo.autorizadoPor?.id,
    extra.supervisor.id,
  );
  igual('(a) Autorizar respondió 200 al supervisor', D.autorizaConteo?.estado, 200);
  const ajusteDelConteo = await c.exigir([200], 'GET', `/inv/ajustes/${conteo.ajusteId}`, {
    token: t,
  });
  igual('AC-1229-2 El ajuste nace del conteo (conteoId)', ajusteDelConteo.conteoId, conteo.id);
  comprueba(
    'AC-1229-2 El ajuste del conteo tiene folio',
    /\S/.test(ajusteDelConteo.folio ?? ''),
    ajusteDelConteo.folio,
  );
  igual(
    'AC-1229-2 La respuesta de autorizar nombra ese ajuste',
    D.autorizaConteo?.ajuste?.id,
    ajusteDelConteo.id,
  );
  comprueba(
    'AC-1229-2 La pantalla muestra el folio del ajuste',
    Boolean(ajusteDelConteo.folio) && (D.ajusteEnPantalla ?? '').includes(ajusteDelConteo.folio),
    D.ajusteEnPantalla,
  );
  const lineaDelConteo = ajusteDelConteo.lineas ?? [];
  igual(
    'AC-1229-2 El ajuste del conteo tiene una sola línea (solo P1 difiere)',
    lineaDelConteo.length,
    1,
  );
  igual(
    'AC-1229-2 Línea del ajuste del conteo: producto',
    lineaDelConteo[0]?.conceptoId,
    extra.productos.P1.id,
  );
  igual(
    'AC-1229-2 Línea del ajuste del conteo: sentido × cantidad',
    Number(lineaDelConteo[0]?.sentido) * Number(lineaDelConteo[0]?.cantidad),
    K.contado.P1 - K.inicial.P1,
  );
  const ajustesEnA = (
    await c.exigir(
      [200],
      'GET',
      `/inv/ajustes?almacenId=${extra.almacenes.A.id}&pagina=1&tamano=200`,
      {
        token: t,
      },
    )
  ).datos;
  igual(
    'AC-1229-2 Exactamente un ajuste con origen en el conteo',
    (ajustesEnA ?? []).filter((a) => a.conteoId === conteo.id).length,
    1,
  );
  igual(
    'AC-1229-2 Un movimiento «ajuste_conteo» de P1 en A con origen en la línea del ajuste del conteo',
    contarDelOrigen(movA, 'ajuste_conteo', 'inv.ajuste_linea', ajusteDelConteo.id),
    1,
  );
  igual(
    'AC-1229-2 P2 no tiene movimiento de conteo (sin diferencia)',
    (fin.movimientos?.['P2.A'] ?? []).filter((m) => m.tipo === 'ajuste_conteo').length,
    0,
  );

  // AC-1229-2: el ajuste manual, uno con su motivo; lo autorizó otra persona.
  const manual = await c.exigir([200], 'GET', `/inv/ajustes/${D.ajusteManual?.id}`, { token: t });
  igual('(b) Estado del ajuste manual', manual.estado, 'autorizado');
  igual(
    'AC-1229-2 El ajuste manual lleva el motivo del catálogo',
    manual.motivoId,
    extra.motivo.id,
  );
  comprueba('(b) El ajuste manual tiene folio', /\S/.test(manual.folio ?? ''), manual.folio);
  igual('(b) Lo solicitó el almacenista', manual.solicitadoPor?.id, extra.almacenista.id);
  igual(
    '(b) Lo autorizó otra persona (el supervisor)',
    manual.autorizadoPor?.id,
    extra.supervisor.id,
  );
  comprueba(
    '(b) El ajuste manual no nació de un conteo ni de un traspaso',
    !manual.conteoId && !manual.traspasoId,
    todo(manual),
  );
  igual(
    '(b) Línea del ajuste manual: sentido × cantidad',
    Number(manual.lineas?.[0]?.sentido) * Number(manual.lineas?.[0]?.cantidad),
    K.ajuste,
  );
  igual(
    'AC-1229-2 Un movimiento «entrada_ajuste» de P1 en A con origen en el ajuste manual',
    contarDelOrigen(movA, 'entrada_ajuste', 'inv.ajuste_linea', manual.id),
    1,
  );

  // AC-1229-2: el traspaso, una salida en A y dos entradas en B.
  const traspaso = await c.exigir([200], 'GET', `/inv/traspasos/${D.traspaso?.id}`, { token: t });
  const lt = traspaso.lineas?.[0] ?? {};
  igual('(c) Estado final del traspaso', traspaso.estado, 'recibido');
  igual('(c) Enviado', Number(lt.cantidadEnviada), K.traspaso);
  igual('(c) Recibido acumulado = enviado', Number(lt.cantidadRecibida), K.recibe[0] + K.recibe[1]);
  igual('(c) Dañado', Number(lt.cantidadDanada), 0);
  igual('(c) Lo autorizó el supervisor', traspaso.autorizadoPor?.id, extra.supervisor.id);
  igual(
    'AC-1229-2 Una «salida_traspaso» de P1 en A con origen en el traspaso',
    contarDelOrigen(movA, 'salida_traspaso', 'inv.traspaso_linea', traspaso.id),
    1,
  );
  igual(
    'AC-1229-2 Dos «entrada_traspaso» de P1 en B con origen en el traspaso',
    contarDelOrigen(movB, 'entrada_traspaso', 'inv.traspaso_recepcion', traspaso.id),
    2,
  );
  igual(
    '(c) Cantidades de las entradas en B, en orden',
    movB
      .filter((m) => m.tipo === 'entrada_traspaso')
      .map((m) => m.cantidad)
      .join(','),
    K.recibe.join(','),
  );

  // AC-1229-3: los dos rechazos dejan la API igual y la pantalla dice lo que respondió el servidor.
  const rechazos = [
    [
      'autorizar el propio conteo',
      'a-cerrado',
      'a-rechazo',
      D.rechazoConteo,
      'inv.conteo.autorizacion_del_contador',
    ],
    [
      'recibir de más',
      'c-recibido-2',
      'c-de-mas',
      D.deMasServidor,
      'inv.traspaso.recibido_mayor_enviado',
    ],
  ];
  for (const [nombre, antes, despues, r, codigo] of rechazos) {
    igual(`AC-1229-3 ${nombre}: el servidor responde 422`, r?.estado, 422);
    igual(`AC-1229-3 ${nombre}: código del servidor`, r?.codigo, codigo);
    comprueba(
      `AC-1229-3 ${nombre}: la pantalla muestra el mensaje del servidor`,
      (r?.pantalla ?? '').includes(MENSAJES[codigo]),
      todo({ pantalla: r?.pantalla, servidor: r?.mensaje }),
    );
  }
  comprueba(
    'AC-1229-3 autorizar el propio conteo: la API queda igual (saldos, movimientos y conteo)',
    firma(P('a-cerrado')) === firma(P('a-rechazo')),
    todo(P('a-rechazo')?.documentos),
  );
  comprueba(
    'AC-1229-3 recibir de más: la API queda igual (saldos, movimientos y traspaso)',
    firma(P('c-recibido-2')) === firma(P('c-de-mas')),
    todo(P('c-de-mas')?.documentos),
  );
  igual(
    'AC-1229-3 Tras el rechazo el conteo sigue cerrado',
    P('a-rechazo')?.documentos?.conteo?.estado,
    'cerrado',
  );
  igual(
    'AC-1229-3 Tras el rechazo el conteo no tiene ajuste',
    P('a-rechazo')?.documentos?.conteo?.ajusteId ?? null,
    null,
  );
  igual('AC-1229-3 Lo que viajó al servidor pedía de más', D.deMasServidor?.pedido, K.deMas);
  comprueba(
    '(c) Sin el servidor, la pantalla tampoco deja recibir de más (no envía nada)',
    D.deMasLocal?.envios === 0 &&
      /no puede exceder lo que falta por llegar/.test(D.deMasLocal?.texto ?? ''),
    todo(D.deMasLocal),
  );

  // AC-1229-4: la sugerencia en pantalla = la de la API = máximo − disponible − en tránsito.
  for (const paso of ['c-enviado', 'd-resurtido']) {
    const x = P(paso);
    const esperado = E[paso]['P1.B'];
    const formula = sugeridaEsperada(K.umbral.maximo, esperado.disponible, esperado.enTransito);
    const api = x?.resurtido;
    const pantalla = x?.resurtidoPantalla ?? {};
    igual(
      `AC-1229-4 ${paso}: sugerida de la API = máximo − disponible − en tránsito`,
      api?.cantidadSugerida,
      formula,
    );
    igual(
      `AC-1229-4 ${paso}: sugerida en pantalla = la de la API`,
      numero(pantalla['Cantidad sugerida']),
      api?.cantidadSugerida,
    );
    igual(
      `AC-1229-4 ${paso}: sugerida en pantalla = la fórmula`,
      numero(pantalla['Cantidad sugerida']),
      formula,
    );
    igual(
      `AC-1229-4 ${paso}: en tránsito en pantalla`,
      numero(pantalla['En tránsito']),
      esperado.enTransito,
    );
    igual(
      `AC-1229-4 ${paso}: disponible en pantalla`,
      numero(pantalla['Disponible']),
      esperado.disponible,
    );
    igual(`AC-1229-4 ${paso}: máximo de la API`, api?.maximo, K.umbral.maximo);
  }
  comprueba(
    'AC-1229-4 Tras enviar, el tránsito pesa en la sugerencia (no es cero)',
    E['c-enviado']['P1.B'].enTransito > 0,
    todo(E['c-enviado']['P1.B']),
  );

  // (e) Kardex: todos los movimientos anteriores, ninguno editado (BR-INV-001); la existencia es saldo derivado (BR-INV-002).
  igual(
    '(e) Kardex de P1 en A: tipos en orden',
    movA.map((m) => m.tipo).join(','),
    'entrada_ajuste,ajuste_conteo,entrada_ajuste,salida_traspaso',
  );
  igual(
    '(e) Kardex de P1 en B: tipos en orden',
    movB.map((m) => m.tipo).join(','),
    'entrada_traspaso,entrada_traspaso',
  );
  for (const [clave, alm] of [
    ['P1.A', 'A'],
    ['P1.B', 'B'],
  ]) {
    const api = fin.movimientos?.[clave] ?? [];
    const pantalla = D.kardex?.[alm] ?? [];
    igual(
      `(e) Kardex ${alm} en pantalla: filas = movimientos de la API`,
      pantalla.length,
      api.length,
    );
    igual(
      `(e) Kardex ${alm} en pantalla: orígenes`,
      pantalla.map((f) => f.origen).join(','),
      api.map((m) => m.origenTipo).join(','),
    );
    igual(
      `(e) Kardex ${alm} en pantalla: existencia resultante`,
      pantalla.map((f) => numero(f.existencia)).join(','),
      api.map((m) => m.existenciaResultante).join(','),
    );
    igual(
      `(e) Kardex ${alm} en pantalla: nada compensado`,
      pantalla.filter((f) => f.compensa).length,
      0,
    );
    let corrida = 0;
    const rotos = [];
    for (const m of api) {
      corrida += m.sentido * m.cantidad;
      if (corrida !== m.existenciaResultante) rotos.push(m.id);
    }
    igual(
      `(e) ${clave}: cada existencia resultante es la suma de los movimientos`,
      rotos.length,
      0,
    );
    igual(
      `(e) ${clave}: la existencia es el saldo de sus movimientos`,
      corrida,
      E['e-kardex'][clave].existencia,
    );
  }
  const editados = [];
  for (const x of pasos)
    for (const [clave, lista] of Object.entries(x.movimientos ?? {}))
      for (const m of lista) {
        const f = fin.movimientos?.[clave]?.find((y) => y.id === m.id);
        if (!f || JSON.stringify(f) !== JSON.stringify(m))
          editados.push({ paso: x.paso, clave, id: m.id });
      }
  igual('(e) Ningún movimiento visto en un paso cambió ni desapareció después', editados.length, 0);
  comprueba(
    '(e) Detalle de movimientos cambiados',
    editados.length === 0,
    todo(editados.slice(0, 5)),
  );
  const compensados = Object.values(fin.movimientos ?? {})
    .flat()
    .filter((m) => m.compensaAId || m.compensadoPorId);
  igual('(e) Ningún movimiento compensa ni está compensado', compensados.length, 0);

  limpieza(v, 'Inventarios');
}
