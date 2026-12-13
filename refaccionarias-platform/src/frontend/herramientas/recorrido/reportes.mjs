// RECORRIDO DE REPORTES (IT-057): siembra lo propio por la API y, tras el guion del navegador (`navegador/reportes.mjs`), comprueba
// contra el servidor real. Datos inventados. Todo lo propio lleva productos RP-001 y RP-002, cajas C7 y C8 y personas «rep…»:
// los totales que se comparan «a mano» se filtran por eso, porque los otros recorridos dejan sus propias ventas en la misma base.
import { randomUUID } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { DATOS, usuarioConOrigen, usuarioConRol } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, sql } from './comun.mjs';

// Productos propios: precio de lista con 16 % de IVA incluido y costo con cuatro decimales distintivos.
const P1 = { codigo: 'RP-001', precio: 116, costo: 41.7321 };
const P2 = { codigo: 'RP-002', precio: 58, costo: 19.3847 };
const dmil = (n) => Math.round(Number(n) * 10000);
const base = (conIva) => Math.round(conIva * 100) / 1.16; // en centavos, sin redondear

// Lo que el guion sabe que vendió (centavos). R1 es el cajero de C7, R2 el de C8 y V la vendedora.
const M = {
  A: { piezas: 2, producto: P1, recibido: 300 }, // 232.00, cambio 68.00
  B: { piezas: 3, producto: P2 }, // 174.00
  C: { piezas: 4, producto: P1 }, // 464.00 a crédito, sin caja
  abono: 100,
  fondoC7: 500,
  fondoC8: 300,
  existenciaAlmacenRep: { [P1.codigo]: 5, [P2.codigo]: 7 },
};
const total = (x) => cts(x.piezas * x.producto.precio);
M.c7 = {
  documentos: 2,
  ventaBruta: total(M.A) + total(M.B), // 406.00
  impuestos: Math.round(0.16 * base(total(M.A) / 100)) + Math.round(0.16 * base(total(M.B) / 100)), // 32.00 + 24.00
  cobradoNeto: total(M.A) + total(M.B) + cts(M.abono), // 506.00
  deVentas: total(M.A) + total(M.B),
  deAbonos: cts(M.abono),
  esperado: cts(M.fondoC7) + total(M.A) + total(M.B) + cts(M.abono), // 1,006.00
};
M.c7.ventaSinImpuesto = M.c7.ventaBruta - M.c7.impuestos;
M.r1 = { documentos: 3, ventaBruta: total(M.A) + total(M.B) + total(M.C) }; // 870.00
M.v = { documentos: 1, ventaBruta: cts(P1.precio) }; // 116.00
M.cartera = total(M.C) - cts(M.abono); // 364.00
// Márgenes de R1 (cualquier caja): costo de las 6 piezas de RP-001 y las 3 de RP-002, en diezmilésimas.
M.margen = {
  [P1.codigo]: { base: cts(6 * P1.precio) / 1.16, costo: dmil(6 * P1.costo) },
  [P2.codigo]: { base: cts(3 * P2.precio) / 1.16, costo: dmil(3 * P2.costo) },
};
// Existencias del almacén propio, fila por fila a centavos.
M.valorAlmacenRep = Object.entries(M.existenciaAlmacenRep).reduce(
  (s, [k, n]) => s + Math.round(n * (k === P1.codigo ? P1.costo : P2.costo) * 100),
  0,
); // 208.66 + 135.69
export const MODELO = M;

export async function preparar(c, s) {
  const t = s.admin;
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const ef = formas.find((f) => f.tipo === 'efectivo');
  // Personas. El administrador de reportes es una copia del rol de origen (ve costos); «sin costo» lleva solo lo de reportes.
  const admin = await usuarioConOrigen(
    c,
    s,
    'Administrador de empresa',
    'repadmin',
    'Administrador de reportes',
  );
  const sinCosto = await usuarioConRol(c, t, s.empresaId, 'repsincosto', 'Gerente sin costos', [
    'rep.ventas.consultar',
    'rep.caja.consultar',
    'rep.inventario.consultar',
    'rep.margen.consultar',
  ]);
  const vendedor = await usuarioConOrigen(c, s, 'Vendedor', 'repvend', 'Vendedora de reportes');
  const r1 = await usuarioConOrigen(c, s, 'Cajero', 'repcaj1', 'Cajero uno de reportes');
  const r2 = await usuarioConOrigen(c, s, 'Cajero', 'repcaj2', 'Cajero dos de reportes');
  const sinPermiso = await usuarioConRol(c, t, s.empresaId, 'repnada', 'Sin permisos de reportes', [
    'cat.producto.consultar',
  ]);

  // Rangos inventados para «antigüedad» (DN-R-02: los reales siguen pendientes). El producto aún no declara la definición del
  // parámetro, así que no se puede fijar por la API: se inserta como en las pruebas de integración de REP.
  sql(
    'INSERT IGNORE INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, ' +
      'niveles_permitidos, valor_por_omision, creado_en) VALUES (UUID_TO_BIN(UUID()), ' +
      "'rep.antiguedad.rangos', 'rep', 'Rangos de prueba.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3))",
  );
  sql(
    'INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) ' +
      `SELECT UUID_TO_BIN(UUID()), id, 'empresa', UUID_TO_BIN('${s.empresaId}'), '1-30,31-60,61+', UTC_TIMESTAMP(3) ` +
      "FROM core_parametro_definicion WHERE codigo = 'rep.antiguedad.rangos'",
  );

  // Mundo propio: dos productos, dos almacenes, dos cajas y un cliente con crédito.
  const almacenRep = await c.exigir([201], 'POST', '/inv/almacenes', {
    token: t,
    cuerpo: { clave: 'REPORTES', nombre: 'Almacén de reportes', tipo: 'vendible' },
  });
  const ids = {};
  for (const p of [P1, P2]) {
    const cp = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: `Pieza ${p.codigo} de reportes`,
        unidadMedidaId: s.unidadId,
        impuestoIds: [s.ivaId],
      },
    });
    ids[p.codigo] = cp.id;
    await c.exigir([201], 'POST', '/cat/precios', {
      token: t,
      cuerpo: { conceptoId: cp.id, listaPrecioId: s.listaId, importe: p.precio },
    });
    for (const [almacenId, cantidad] of [
      [s.almacenId, 30],
      [almacenRep.id, M.existenciaAlmacenRep[p.codigo]],
    ])
      await c.exigir([201], 'POST', '/inv/movimientos', {
        token: t,
        cuerpo: {
          tipo: 'entrada_ajuste',
          conceptoId: cp.id,
          almacenId,
          cantidad,
          costoUnitario: p.costo,
          motivoId: s.motivoInvId,
          observaciones: 'Existencia inicial de reportes',
        },
      });
  }
  const c7 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'C7', nombre: 'Caja siete' },
  });
  const c8 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'C8', nombre: 'Caja ocho' },
  });
  const cliente = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Clientela de Reportes SA',
      roles: ['cliente'],
      confirmaDistinto: true,
    },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${cliente.id}`, {
    token: t,
    cuerpo: { limite: DATOS.limiteCredito, diasPlazo: DATOS.diasPlazo },
  });

  const t1 = (await c.iniciarSesion(r1.acceso, r1.contrasena)).token;
  const t2 = (await c.iniciarSesion(r2.acceso, r2.contrasena)).token;
  const tv = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  const turno1 = await c.exigir([201], 'POST', '/pos/turnos', {
    token: t1,
    cuerpo: { cajaId: c7.id, fondoInicial: M.fondoC7 },
  });
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: t2,
    cuerpo: { cajaId: c8.id, fondoInicial: M.fondoC8 },
  });
  const vender = (token, x, recibido) =>
    c.exigir([201], 'POST', '/pos/ventas', {
      token,
      cuerpo: {
        documentoId: randomUUID(),
        lineas: [{ lineaId: randomUUID(), conceptoId: ids[x.producto.codigo], cantidad: x.piezas }],
        totalEsperado: x.piezas * x.producto.precio,
        aCredito: false,
        pagos: [
          {
            pagoId: randomUUID(),
            formaPagoId: ef.clave,
            importe: recibido ?? x.piezas * x.producto.precio,
          },
        ],
      },
    });
  await vender(t1, M.A, M.A.recibido);
  await vender(t1, M.B);
  await vender(t2, { piezas: 1, producto: P2 });
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: t1,
    cuerpo: {
      documentoId: randomUUID(),
      clienteId: cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: ids[P1.codigo], cantidad: M.C.piezas }],
      totalEsperado: total(M.C) / 100,
      aCredito: true,
    },
  });
  await c.exigir([201], 'POST', '/pos/cobros', {
    token: t1,
    cuerpo: {
      documentoTipo: 'fin.abono',
      documentoId: randomUUID(),
      pagos: [{ pagoId: randomUUID(), formaPagoId: ef.clave, importe: M.abono }],
      abono: { terceroId: cliente.id, excedente: 'saldoFavor' },
    },
  });
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: tv,
    cuerpo: {
      documentoId: randomUUID(),
      clienteId: cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: ids[P1.codigo], cantidad: 1 }],
      totalEsperado: P1.precio,
      aCredito: false,
    },
  });
  // El corte de C7 sin diferencia; el turno de C8 queda abierto (sin esperado en el reporte de cortes).
  const turnoVigente = await c.exigir([200], 'GET', `/pos/turnos/${turno1.id}`, { token: t1 });
  await c.exigir([200, 201], 'POST', `/pos/turnos/${turno1.id}/corte`, {
    token: t1,
    cuerpo: {
      corteId: randomUUID(),
      version: turnoVigente.version,
      declarado: [{ formaPagoId: ef.clave, importe: M.c7.esperado / 100 }],
    },
  });
  return {
    tokenTerminal: c.tokenTerminal,
    personas: { admin, sinCosto, vendedor, r1, r2, sinPermiso },
    adminDeApi: { acceso: 'admin', contrasena: s.claveAdmin },
    clienteId: cliente.id,
  };
}

// ---------------------------------------------------------------- lectura de los archivos descargados
const unzip = (archivo, interior) => {
  const r = spawnSync('unzip', ['-p', archivo, interior], {
    encoding: 'utf8',
    maxBuffer: 64 << 20,
  });
  return r.status === 0 ? r.stdout : '';
};
const sinXml = (t) =>
  t
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&quot;/g, '"')
    .replace(/&apos;/g, "'")
    .replace(/&amp;/g, '&');

/** Las celdas de la primera hoja, por filas: texto (en línea o compartido) o número tal cual. */
export function leerHoja(archivo) {
  const comp = unzip(archivo, 'xl/sharedStrings.xml');
  const compartidas = [...comp.matchAll(/<(?:x:)?si>([\s\S]*?)<\/(?:x:)?si>/g)].map((m) =>
    sinXml([...m[1].matchAll(/<(?:x:)?t[^>]*>([\s\S]*?)<\/(?:x:)?t>/g)].map((x) => x[1]).join('')),
  );
  const hoja = unzip(archivo, 'xl/worksheets/sheet1.xml');
  const filas = [];
  for (const f of hoja.matchAll(/<(?:x:)?row(?:\s[^>]*[^/>])?>([\s\S]*?)<\/(?:x:)?row>/g)) {
    const celdas = [];
    for (const c of f[1].matchAll(/<(?:x:)?c ([^>]*?)(?:\/>|>([\s\S]*?)<\/(?:x:)?c>)/g)) {
      const tipo = /t="(\w+)"/.exec(c[1])?.[1];
      const cuerpo = c[2] ?? '';
      if (tipo === 'inlineStr')
        celdas.push(
          sinXml(
            [...cuerpo.matchAll(/<(?:x:)?t[^>]*>([\s\S]*?)<\/(?:x:)?t>/g)]
              .map((x) => x[1])
              .join(''),
          ),
        );
      else if (tipo === 's')
        celdas.push(compartidas[Number(/<(?:x:)?v>(\d+)<\/(?:x:)?v>/.exec(cuerpo)?.[1])] ?? '');
      else celdas.push(/<(?:x:)?v>([^<]*)<\/(?:x:)?v>/.exec(cuerpo)?.[1] ?? '');
    }
    filas.push(celdas);
  }
  return filas;
}
export function leerPdf(archivo) {
  const r = spawnSync('pdftotext', ['-layout', archivo, '-'], {
    encoding: 'utf8',
    maxBuffer: 64 << 20,
  });
  return r.status === 0 ? r.stdout : '';
}
export const sinEspacios = (t) => String(t).replace(/\s+/g, '');
export const numeroDe = (t) => Number(String(t ?? '').replace(/[^\d.-]/g, ''));

/** `GET` como una persona, con su clave. */
async function como(c, p) {
  return (await c.iniciarSesion(p.acceso, p.contrasena)).token;
}
const consulta = (url) => url.replace(/^.*\/api\/v1/, '');

export async function comprobar({ c, s, v, extra, estado }) {
  const D = v.datos.reportes ?? {};
  const tokens = {};
  const tokenDe = async (quien) => (tokens[quien] ??= await como(c, extra.personas[quien]));
  comprueba(
    'Reportes: el guion llegó al final de todas sus partes',
    D.terminado === true,
    JSON.stringify(D.pendiente ?? ''),
  );

  // 1. Lo que la pantalla mostró es lo que el servidor devuelve ahora (sin `generadoEn`, que cambia).
  let comparadas = 0;
  const distintas = [];
  const sinHora = (r) => JSON.stringify({ ...r, generadoEn: undefined });
  for (const q of D.consultas ?? []) {
    if (q.estado !== 200) continue;
    const token = await tokenDe(q.quien);
    const r = await c.llamar('GET', consulta(q.url), { token });
    comparadas++;
    if (r.estado !== 200 || sinHora(r.cuerpo) !== sinHora(q.cuerpo))
      distintas.push(`${q.quien} ${q.url} -> ${r.estado}`);
  }
  igual(
    'Respuestas que recibió la pantalla distintas de las del servidor ahora',
    distintas.length,
    0,
  );
  comprueba('Detalle de las distintas', distintas.length === 0, distintas.slice(0, 5).join(' | '));
  comprueba(
    `Se compararon consultas con el servidor (${comparadas})`,
    comparadas >= 40,
    `comparadas=${comparadas}`,
  );
  igual(
    'La pantalla escribió cada celda y cada total como lo manda el servidor (discrepancias)',
    (D.discrepancias ?? []).length,
    0,
  );
  comprueba(
    'Detalle de discrepancias',
    (D.discrepancias ?? []).length === 0,
    JSON.stringify((D.discrepancias ?? []).slice(0, 5)),
  );
  // Selectores: las opciones del filtro en pantalla son las del servidor.
  let opcionesIguales = 0;
  const opcionesDistintas = [];
  for (const o of D.opciones ?? []) {
    const r = await c.llamar(
      'GET',
      `/rep/${o.reporte}/opciones/${o.filtro}?desde=${o.desde}&hasta=${o.hasta}&pagina=1&tamano=20`,
      { token: await tokenDe(o.quien) },
    );
    const nombres = (r.cuerpo?.datos ?? []).map((x) => x.nombre);
    const ok = r.estado === 200 && JSON.stringify(nombres) === JSON.stringify(o.enPantalla);
    ok
      ? opcionesIguales++
      : opcionesDistintas.push(
          `${o.reporte}/${o.filtro}: pantalla=${JSON.stringify(o.enPantalla)} servidor=${JSON.stringify(nombres)}`,
        );
  }
  igual('Selectores con opciones distintas de las del servidor', opcionesDistintas.length, 0);
  comprueba(
    'Detalle de selectores',
    opcionesDistintas.length === 0,
    opcionesDistintas.slice(0, 3).join(' | '),
  );
  comprueba(
    `Se revisaron selectores con opciones reales (${opcionesIguales})`,
    opcionesIguales >= 8,
    `iguales=${opcionesIguales}`,
  );
  // Ningún reporte de la lista se quedó sin abrir.
  const definidos = (D.lista ?? []).map((x) => x.reporte);
  const abiertos = new Set(
    (D.consultas ?? []).filter((q) => q.quien === 'admin').map((q) => q.reporte),
  );
  igual(
    'Reportes de la lista que el guion no abrió',
    definidos.filter((x) => !abiertos.has(x)).join(',') || 'ninguno',
    'ninguno',
  );
  comprueba(
    `Hay reportes en la lista (${definidos.length})`,
    definidos.length >= 17,
    definidos.join(','),
  );

  // 2. Cifras que el guion sabe: lo vendido, cobrado, debido y existente.
  const K = D.conocidos ?? {};
  const n = (x) => numeroDe(x);
  const cts2 = (x) => cts(n(x));
  igual('C7: documentos', n(K.ventasC7?.totales?.documentos), 2);
  igual('C7: venta bruta', cts2(K.ventasC7?.totales?.ventaBruta), M.c7.ventaBruta);
  igual('C7: venta neta', cts2(K.ventasC7?.totales?.ventaNeta), M.c7.ventaBruta);
  igual('C7: impuestos', cts2(K.ventasC7?.totales?.impuestos), M.c7.impuestos);
  igual(
    'C7: venta sin impuestos',
    cts2(K.ventasC7?.totales?.ventaNetaSinImpuesto),
    M.c7.ventaSinImpuesto,
  );
  igual(
    'R1: documentos (dos de caja y uno a crédito)',
    n(K.vendedoresR1?.totales?.documentos),
    M.r1.documentos,
  );
  igual('R1: venta bruta', cts2(K.vendedoresR1?.totales?.ventaBruta), M.r1.ventaBruta);
  igual('Cobros de C7: neto', cts2(K.cobrosC7?.totales?.neto), M.c7.cobradoNeto);
  igual('Cobros de C7: de ventas', cts2(K.cobrosC7?.totales?.deVentas), M.c7.deVentas);
  igual('Cobros de C7: de abonos', cts2(K.cobrosC7?.totales?.deAbonos), M.c7.deAbonos);
  igual('Corte de C7: esperado', cts2(K.cortesC7?.totales?.esperado), M.c7.esperado);
  igual('Corte de C7: declarado', cts2(K.cortesC7?.totales?.declarado), M.c7.esperado);
  igual('Corte de C7: diferencia', cts2(K.cortesC7?.totales?.diferencia), 0);
  igual(
    'Corte de C8: el turno abierto no muestra esperado',
    K.cortesC8?.filaAbierta?.esperado ?? '—',
    '—',
  );
  igual(
    'Cartera: saldo del cliente propio (crédito 464.00 − abono 100.00)',
    cts2(K.cartera?.fila?.saldo),
    M.cartera,
  );
  igual('Cartera: nada vencido', cts2(K.cartera?.fila?.vencido), 0);
  igual('Existencias del almacén propio: filas', K.existenciasRep?.filas, 2);
  igual(
    'Existencias del almacén propio: valor (a centavos por fila)',
    cts2(K.existenciasRep?.totales?.valor),
    M.valorAlmacenRep,
  );
  igual(
    'Vendedora: solo su documento (116.00)',
    cts2(K.vendedoraVentas?.totales?.ventaBruta),
    M.v.ventaBruta,
  );
  igual('Vendedora: un documento', n(K.vendedoraVentas?.totales?.documentos), 1);
  igual(
    'Cajero de C7: su efectivo es el de su turno',
    cts2(K.cajeroCobros?.totales?.neto),
    M.c7.cobradoNeto,
  );
  igual('Cajero de C7: solo ve su corte', K.cajeroCortes?.filas, 1);
  // Márgenes de R1 con costo, a mano.
  const mg = K.margenesR1?.filas ?? [];
  for (const [codigo, x] of Object.entries(M.margen)) {
    const f = mg.find((r) => String(r.grupo ?? r.producto ?? r.codigo ?? '').includes(codigo));
    comprueba(`Márgenes: hay fila de ${codigo}`, Boolean(f), JSON.stringify(mg).slice(0, 300));
    if (!f) continue;
    igual(
      `Márgenes ${codigo}: costo (importe de dos decimales, redondeado)`,
      cts2(f.costo),
      Math.round(x.costo / 100),
    );
    igual(`Márgenes ${codigo}: venta sin impuesto`, cts2(f.ventaSinImpuesto), Math.round(x.base));
  }
  // Sin costo: ni columna ni total ni valor en la pantalla de quien no lo tiene.
  const SC = D.sinCosto ?? {};
  igual('Sin costo: columnas o totales de costo en pantalla', (SC.clavesDeCosto ?? []).length, 0);
  comprueba(
    'Sin costo: detalle',
    (SC.clavesDeCosto ?? []).length === 0,
    JSON.stringify(SC.clavesDeCosto),
  );
  igual(
    'Sin costo: la venta sin impuesto de márgenes sí se ve',
    cts2(SC.ventaSinImpuesto),
    Math.round(M.margen[P1.codigo].base + M.margen[P2.codigo].base),
  );
  igual(
    'Sin costo: ningún texto de pantalla trae un costo ni un margen conocido',
    (SC.textosConValor ?? []).length,
    0,
  );

  // 3. Archivos descargados: se abren y se comparan con la pantalla y con el servidor.
  const carpeta = join(estado.carpeta, 'pw', 'descargas');
  const archivos = existsSync(carpeta) ? readdirSync(carpeta) : [];
  comprueba(
    `Se descargaron archivos (${archivos.length})`,
    archivos.length >= 4,
    archivos.join(', '),
  );
  for (const e of D.exportaciones ?? []) {
    const ruta = join(carpeta, e.archivo);
    comprueba(`Exportación «${e.etiqueta}»: el archivo existe`, existsSync(ruta), e.archivo);
    if (!existsSync(ruta)) continue;
    if (e.formato === 'xlsx') {
      const filas = leerHoja(ruta);
      const plano = filas.flat().join('\u0001');
      comprueba(
        `Exportación «${e.etiqueta}»: la hoja trae filas`,
        filas.length > 3,
        `filas=${filas.length}`,
      );
      for (const t of e.titulos ?? [])
        comprueba(`Exportación «${e.etiqueta}»: columna «${t}»`, plano.includes(t), '');
      for (const tt of e.prohibidos ?? [])
        comprueba(`Exportación «${e.etiqueta}»: sin «${tt}»`, !plano.includes(tt), tt);
      for (const x of e.valores ?? []) {
        // Los números van como número; se comparan sin formato.
        const ok = filas
          .flat()
          .some(
            (cel) =>
              cel === x ||
              (x !== '' &&
                Number.isFinite(Number(x)) &&
                cel !== '' &&
                Math.abs(Number(cel) - Number(x)) < 0.00005),
          );
        comprueba(`Exportación «${e.etiqueta}»: trae ${x}`, ok, '');
      }
      if (e.filasEsperadas !== undefined) {
        const encabezado = filas.findIndex((f) => (e.titulos ?? []).every((t) => f.includes(t)));
        const datos =
          encabezado < 0 ? [] : filas.slice(encabezado + 1).filter((f) => f.some((x) => x !== ''));
        comprueba(
          `Exportación «${e.etiqueta}»: al menos las ${e.filasEsperadas} filas del servidor`,
          datos.length >= e.filasEsperadas,
          `filas de datos=${datos.length}`,
        );
      }
    } else {
      const texto = leerPdf(ruta);
      const plano = sinEspacios(texto);
      comprueba(
        `Exportación «${e.etiqueta}»: el PDF trae texto`,
        texto.length > 100,
        `largo=${texto.length}`,
      );
      for (const t of e.titulos ?? [])
        comprueba(
          `Exportación «${e.etiqueta}»: PDF con «${t}»`,
          plano.includes(sinEspacios(t)),
          '',
        );
      for (const tt of e.prohibidos ?? [])
        comprueba(
          `Exportación «${e.etiqueta}»: PDF sin «${tt}»`,
          !plano.includes(sinEspacios(tt)),
          tt,
        );
      for (const x of e.valoresPdf ?? [])
        comprueba(`Exportación «${e.etiqueta}»: PDF con ${x}`, plano.includes(sinEspacios(x)), '');
    }
  }

  // 4. Permisos, módulo y red.
  const P = D.permisos ?? {};
  for (const [k, v1] of Object.entries(P))
    comprueba(`Permisos: ${k}`, v1.ok === true, JSON.stringify(v1.detalle ?? ''));
  const R = D.red ?? {};
  for (const [k, v1] of Object.entries(R))
    comprueba(`Red: ${k}`, v1.ok === true, JSON.stringify(v1.detalle ?? ''));
  const T = D.teclado ?? {};
  for (const [k, v1] of Object.entries(T))
    comprueba(`Teclado: ${k}`, v1.ok === true, JSON.stringify(v1.detalle ?? ''));
  for (const [k, v1] of Object.entries(D.estados ?? {}))
    comprueba(`Estados: ${k}`, v1.ok === true, JSON.stringify(v1.detalle ?? ''));
  limpieza(v, 'Reportes');
  // Bitácora: cada exportación y cada descarga queda registrada, sin contenido (BR-CORE-003).
  const exportadas = (D.exportaciones ?? []).length;
  comprueba(`Se pidieron exportaciones (${exportadas})`, exportadas >= 6, '');
}
