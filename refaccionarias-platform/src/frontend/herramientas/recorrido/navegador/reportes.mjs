// Guion de reportes (IT-057). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Opera la pantalla de reportes como lo haría la
// gente (clics, teclado) y nunca recarga la página. Anota en `observado.datos.reportes` lo que se vio; el orquestador (`reportes.mjs`)
// lo compara con el servidor, con los archivos descargados y con sus cuentas.
import { mkdirSync } from 'node:fs';
import {
  entrar,
  foto,
  irA,
  limpio,
  observado,
  paso,
  siembra,
  sinDesbordeHorizontal,
} from './lib.mjs';
import { diaDeVenta } from './dia-de-venta.mjs';

const SIEMPRE = '1. La lista de reportes del administrador'; // la lista se carga siempre: las demás fases la usan

const COSTOS = new Set([
  'costoPromedio',
  'valor',
  'valorPositivo',
  'valorNegativo',
  'valorEnTransito',
  'sinCosto',
  'ventaSinCosto',
  'costoUnitario',
  'costo',
  'margen',
  'margenPorcentaje',
]);
const SALIDA = '/pw/descargas';
const esc = (t) => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

// El formato que debe tener cada cifra, escrito aparte del de la aplicación (es-MX).
const NUM = (min, max) =>
  new Intl.NumberFormat('es-MX', { minimumFractionDigits: min, maximumFractionDigits: max });
const F = { importe: NUM(2, 2), costo: NUM(4, 4), cantidad: NUM(0, 4), entero: NUM(0, 0) };
function fmt(tipo, v) {
  if (v === null || v === undefined || v === '')
    return ['texto', 'codigo'].includes(tipo)
      ? ''
      : ['importe', 'costo', 'cantidad', 'entero', 'porcentaje'].includes(tipo)
        ? '—'
        : '';
  const n = Number(v);
  switch (tipo) {
    case 'importe':
    case 'costo':
    case 'cantidad':
    case 'entero':
      return Number.isFinite(n) ? F[tipo].format(n) : '—';
    case 'porcentaje':
      return Number.isFinite(n) ? `${F.importe.format(n)} %` : '—';
    case 'logico':
      return v === true || v === 'true' ? 'Sí' : 'No';
    case 'persona':
      return typeof v === 'object' ? String(v.nombre ?? '') : String(v);
    case 'fecha':
      return /^\d{4}-\d{2}-\d{2}/.test(String(v))
        ? String(v).slice(0, 10).split('-').reverse().join('/')
        : String(v);
    case 'fechaHora':
      return null; // depende de la zona del navegador: no se compara
    default:
      return String(v);
  }
}

const D = {
  consultas: [],
  discrepancias: [],
  opciones: [],
  conocidos: {},
  exportaciones: [],
  permisos: {},
  red: {},
  teclado: {},
  estados: {},
  sinCosto: { clavesDeCosto: [], textosConValor: [] },
  lista: [],
  fallas: [],
};

async function api(siembra, persona, metodo, ruta, cuerpo) {
  const cab = { 'Content-Type': 'application/json', 'X-Dispositivo': siembra.tokenTerminal };
  const ini = await fetch(siembra.api + '/core/sesiones', {
    method: 'POST',
    headers: cab,
    body: JSON.stringify({ nombreAcceso: persona.acceso, contrasena: persona.contrasena }),
  });
  const token = (await ini.json()).tokens.tokenAcceso;
  const r = await fetch(siembra.api + ruta, {
    method: metodo,
    headers: {
      ...cab,
      Authorization: `Bearer ${token}`,
      ...(metodo !== 'GET' ? { 'Idempotency-Key': crypto.randomUUID() } : {}),
    },
    body: cuerpo === undefined ? undefined : JSON.stringify(cuerpo),
  });
  const texto = await r.text();
  let json = null;
  try {
    json = texto ? JSON.parse(texto) : null;
  } catch {
    /* no era JSON */
  }
  return { estado: r.status, cuerpo: json, texto };
}

/** Cambia un parámetro de empresa; si el servidor pide la versión vigente, la lee y repite una vez. */
async function ponerParametro(siembra, codigo, valor) {
  let r = await api(siembra, siembra.adminDeApi, 'PUT', `/core/parametros/${codigo}`, {
    nivel: 'empresa',
    valor: Number(valor),
  });
  if (r.estado === 200) return r;
  const l = await api(siembra, siembra.adminDeApi, 'GET', '/core/parametros');
  const buscar = (x) =>
    x && typeof x === 'object'
      ? x.codigo === codigo
        ? x
        : Object.values(x).map(buscar).find(Boolean)
      : null;
  const f = buscar(l.cuerpo);
  const version = f?.version ?? f?.valores?.find?.((v) => v.nivel === 'empresa')?.version;
  r = await api(siembra, siembra.adminDeApi, 'PUT', `/core/parametros/${codigo}`, {
    nivel: 'empresa',
    valor: Number(valor),
    version,
  });
  return r;
}

// ------------------------------------------------------------------ lectura de la pantalla
async function leer(p) {
  return p.evaluate(() => {
    const t = document.querySelector('app-tabla-reporte table');
    const txt = (e) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim();
    return {
      hay: Boolean(t),
      titulos: t
        ? [...t.querySelectorAll('thead th')].map((th) =>
            txt(th.querySelector('button')?.firstChild),
          )
        : [],
      orden: t ? [...t.querySelectorAll('thead th')].map((th) => th.getAttribute('aria-sort')) : [],
      filas: t
        ? [...t.querySelectorAll('tbody tr:not([data-redondeo])')].map((tr) =>
            [...tr.querySelectorAll('td')].map(txt),
          )
        : [],
      redondeo: Boolean(t?.querySelector('tbody tr[data-redondeo]')),
      totales: t
        ? [...t.querySelectorAll('tfoot td')].map((td) => ({
            clave: td.dataset.clave ?? null,
            texto: txt(td),
          }))
        : [],
      otros: [...document.querySelectorAll('[data-otros-totales] > div')].map((d) => ({
        titulo: txt(d.querySelector('dt')),
        valor: txt(d.querySelector('dd')),
      })),
      avisos: [...document.querySelectorAll('[data-aviso-servidor]')].map(txt),
      vacio: Boolean(document.querySelector('[data-vacio]')),
      error: txt(document.querySelector('[data-error]')),
      pie: txt(document.querySelector('app-pie-paginacion [data-resumen]')),
    };
  });
}

/** Lo que la pantalla escribió contra lo que el servidor mandó: cada celda, cada total, el redondeo y los avisos. */
function comparar(donde, def, cuerpo, pantalla, conCosto) {
  const mal = (m) => D.discrepancias.push(`${donde}: ${m}`);
  const cols = cuerpo.columnas;
  if (!conCosto) {
    const malas = [...cols.map((c) => c.clave), ...Object.keys(cuerpo.totales ?? {})].filter((k) =>
      COSTOS.has(k),
    );
    for (const k of malas) D.sinCosto.clavesDeCosto.push(`${donde}:${k}`);
  }
  const visibles = cols.filter((c) => conCosto || !COSTOS.has(c.clave));
  if (JSON.stringify(pantalla.titulos) !== JSON.stringify(visibles.map((c) => c.titulo)))
    return mal(
      `encabezados ${JSON.stringify(pantalla.titulos)} != ${JSON.stringify(visibles.map((c) => c.titulo))}`,
    );
  const n = Math.min(cuerpo.datos.length, 50);
  if (pantalla.filas.length !== n) return mal(`filas en pantalla ${pantalla.filas.length} != ${n}`);
  pantalla.filas.forEach((cel, i) =>
    visibles.forEach((c, j) => {
      const e = fmt(c.tipo, cuerpo.datos[i][c.clave]);
      if (e !== null && limpio(cel[j] ?? '') !== limpio(e))
        mal(`fila ${i + 1} «${c.titulo}»: pantalla «${cel[j]}» servidor «${e}»`);
    }),
  );
  for (const t of pantalla.totales.slice(1)) {
    if (!t.clave) continue;
    const c = visibles.find((x) => x.clave === t.clave);
    const e = c && t.clave in (cuerpo.totales ?? {}) ? fmt(c.tipo, cuerpo.totales[t.clave]) : '';
    if (e !== null && limpio(t.texto) !== limpio(e))
      mal(`total «${t.clave}»: pantalla «${t.texto}» servidor «${e}»`);
  }
  if (!new RegExp(`Total de los ${cuerpo.total} registros`).test(pantalla.totales[0]?.texto ?? ''))
    mal(`el pie dice «${pantalla.totales[0]?.texto}» y son ${cuerpo.total}`);
  const claves = new Set(visibles.map((c) => c.clave));
  for (const d of def.totales ?? []) {
    if (
      d.clave === 'redondeo' ||
      claves.has(d.clave) ||
      !(d.clave in (cuerpo.totales ?? {})) ||
      (!conCosto && COSTOS.has(d.clave))
    )
      continue;
    const o = pantalla.otros.find((x) => x.titulo === d.titulo);
    const e = fmt(d.tipo, cuerpo.totales[d.clave]);
    if (!o) mal(`falta el total «${d.titulo}»`);
    else if (e !== null && limpio(o.valor) !== limpio(e))
      mal(`total «${d.titulo}»: pantalla «${o.valor}» servidor «${e}»`);
  }
  if (
    'redondeo' in (cuerpo.totales ?? {}) &&
    pantalla.redondeo !== (Number(cuerpo.totales.redondeo) !== 0)
  )
    mal(`renglón de redondeo ${pantalla.redondeo} y redondeo ${cuerpo.totales.redondeo}`);
  if (JSON.stringify(pantalla.avisos) !== JSON.stringify(cuerpo.avisos.map((a) => a.mensaje)))
    mal(
      `avisos ${JSON.stringify(pantalla.avisos)} != ${JSON.stringify(cuerpo.avisos.map((a) => a.mensaje))}`,
    );
}

// ------------------------------------------------------------------ operar la pantalla
const asentar = async (p) => {
  await p.waitForFunction(() => {
    const e = document.querySelector('.estado-filtros')?.textContent ?? '';
    return !e.includes('Consultando') && !e.includes('Cambió un filtro');
  });
  await p.waitForTimeout(250);
};
const esConsulta = (reporte) => (r) =>
  r.request().method() === 'GET' &&
  new RegExp(`/api/v1/rep/${esc(reporte)}(\\?|$)`).test(r.url()) &&
  !/formato=/.test(r.url());

const ESPERA_MS = 8000;
const nombreDeArchivo = (t) => t.replace(/[^\wáéíóúñ.-]+/g, '_').slice(0, 80);
/** Al fallar una consulta: captura, lo que la pantalla decía y las últimas peticiones, para saber la causa sin repetir. */
async function conCausa(p, quien, def, nota, que, e, desde) {
  const archivo = `fallo-${quien}-${nombreDeArchivo(def.reporte + '-' + nota)}`;
  await p.screenshot({ path: `/fotos/${archivo}.png` }).catch(() => {});
  const pantalla = await p
    .evaluate(() => ({
      estado: document.querySelector('.estado-filtros')?.textContent?.trim() ?? null,
      error:
        document
          .querySelector('[data-error], [data-error-filtros], [data-error-opciones]')
          ?.textContent?.trim() ?? null,
      abiertas: [...document.querySelectorAll('[role=listbox]')].length,
      url: location.pathname + location.search,
    }))
    .catch(() => ({}));
  const peticiones = observado.ultimas.slice(Math.max(0, desde - 1)).slice(-8);
  return new Error(
    `${quien}/${def.reporte} ${nota}: ${que}. Pantalla ${JSON.stringify(pantalla)}. Peticiones ${JSON.stringify(peticiones)}. Captura ${archivo}.png. ${String(
      e?.message ?? e,
    )
      .replace(/\s+/g, ' ')
      .slice(0, 1500)}`,
  );
}

/**
 * Una notificación a la vista no puede quedar sobre la paginación ni sobre otro botón del área de trabajo o del pie (IT-057):
 * va completa dentro de la barra superior y no tapa ningún control. Devuelve `null` si no hay aviso a la vista.
 * «Tapa» es que, quitado el aviso, el control se vería en ese punto: con la página desplazada (DEC-255) los campos pasan bajo la
 * barra superior fija, que ya los oculta, y el aviso no les quita nada.
 */
async function avisoSinTapar(p) {
  return p.evaluate(() => {
    const nota = document.querySelector('ui-notificaciones .nota');
    if (!nota) return null;
    const n = nota.getBoundingClientRect();
    // Puntos del cruce entre el aviso y el control: bordes (a 1 px) y centro, en las dos direcciones.
    const cruce = (a, b) => (a + 1 < b - 1 ? [a + 1, (a + b) / 2, b - 1] : [(a + b) / 2]);
    const toca = (x) => {
      const r = x.getBoundingClientRect();
      const [izq, der] = [Math.max(r.left, n.left), Math.min(r.right, n.right)];
      const [arr, aba] = [Math.max(r.top, n.top), Math.min(r.bottom, n.bottom)];
      if (izq >= der || arr >= aba) return false;
      return cruce(izq, der).some((cx) =>
        cruce(arr, aba).some((cy) => x.contains(document.elementFromPoint(cx, cy))),
      );
    };
    const barra = document.querySelector('.barra-superior').getBoundingClientRect();
    nota.style.visibility = 'hidden'; // para preguntar qué hay debajo
    const tapados = [...document.querySelectorAll('button, a, input, select')]
      .filter((x) => !nota.contains(x) && toca(x))
      .map((x) => x.textContent.trim() || x.getAttribute('aria-label') || x.tagName);
    nota.style.visibility = '';
    return {
      dentro: n.bottom <= barra.bottom,
      alto: n.height,
      texto: nota.querySelector('.texto')?.textContent,
      url: location.pathname + location.search,
      desplazado: Math.round(window.scrollY),
      tapados,
    };
  });
}

/** Hace `accion`, espera la consulta que provoca y la deja anotada junto con lo que la pantalla escribió. */
async function consultar(
  p,
  quien,
  def,
  accion,
  { nota = '', conCosto = true, opcional = false } = {},
) {
  const aviso = await avisoSinTapar(p);
  if (aviso && (!aviso.dentro || aviso.tapados.length))
    D.estados['un aviso no tapa botones'] = { ok: false, detalle: JSON.stringify(aviso) };
  else if (aviso)
    D.estados['un aviso no tapa botones'] ??= { ok: true, detalle: JSON.stringify(aviso) };
  const espera = p.waitForResponse(esConsulta(def.reporte), {
    timeout: opcional ? 4000 : ESPERA_MS,
  });
  espera.catch(() => {}); // si la acción falla antes, esta espera no debe quedar sin atender
  const antes = observado.ultimas.length;
  try {
    await accion();
  } catch (e) {
    if (opcional) return null;
    throw await conCausa(p, quien, def, nota, 'la acción no se pudo hacer', e, antes);
  }
  let r;
  try {
    r = await espera;
  } catch (e) {
    if (opcional) return null;
    throw await conCausa(
      p,
      quien,
      def,
      nota,
      `no llegó la consulta en ${ESPERA_MS / 1000} s`,
      e,
      antes,
    );
  }
  const cuerpo = r.status() === 200 ? await r.json() : await r.json().catch(() => null);
  await asentar(p);
  const q = { quien, reporte: def.reporte, nota, url: r.url(), estado: r.status(), cuerpo };
  D.consultas.push(q);
  if (r.status() === 200) {
    const pantalla = await leer(p);
    if (cuerpo.datos.length)
      comparar(`${quien}/${def.reporte}${nota ? ' ' + nota : ''}`, def, cuerpo, pantalla, conCosto);
    else if (!pantalla.vacio)
      D.discrepancias.push(`${quien}/${def.reporte} ${nota}: sin datos y la pantalla no lo dice`);
    q.pantalla = pantalla;
  }
  return q;
}

async function aLaLista(p) {
  // Ya en la lista, pulsar «Reportes» no vuelve a pedirla: no hay respuesta que esperar (la espera de 15 s del primer intento era esto).
  const yaEstaba = /\/reportes\/?$/.test(new URL(p.url()).pathname);
  const respuesta = yaEstaba
    ? null
    : p.waitForResponse((r) => r.request().method() === 'GET' && /\/api\/v1\/rep$/.test(r.url()), {
        timeout: ESPERA_MS,
      });
  await irA(p, 'Reportes');
  const r = await respuesta;
  await p.locator('a[data-reporte], [data-sin-reportes]').first().waitFor();
  return r ? (r.status() === 200 ? (await r.json()).datos : null) : [];
}

async function abrir(p, quien, def, opciones = {}) {
  const tarjeta = p
    .locator('a[data-reporte]')
    .filter({ has: p.locator('strong', { hasText: new RegExp(`^${esc(def.titulo)}$`) }) });
  const q = await consultar(
    p,
    quien,
    def,
    async () => {
      await tarjeta.first().click();
    },
    { nota: 'al abrir', opcional: true, ...opciones },
  );
  await p.locator('#titulo-reporte', { hasText: def.titulo }).waitFor();
  await asentar(p).catch(() => {});
  return q;
}

async function elegir(p, titulo, texto) {
  const combo = p.getByRole('combobox', { name: titulo, exact: true });
  await combo.click();
  const lista = p.getByRole('option');
  await lista.first().waitFor();
  const todos = (await lista.allInnerTexts()).map(limpio);
  const o = typeof texto === 'number' ? lista.nth(texto) : lista.filter({ hasText: texto }).first();
  await o.click();
  return todos;
}
const cerrarLista = async (p) => {
  if (await p.getByRole('listbox').count()) await p.keyboard.press('Escape');
};
const consultarYa = (p) => p.locator('[data-consultar]').click();

/** Los textos de las opciones que el servidor ofrece, tal como los ve la persona (sin «Todos»). */
async function opcionesEnPantalla(p, titulo) {
  const combo = p.getByRole('combobox', { name: titulo, exact: true });
  await combo.click();
  const lista = p.getByRole('option');
  await lista.first().waitFor();
  const t = (await lista.allInnerTexts()).map(limpio).filter((x) => x !== 'Todos');
  await p.keyboard.press('Escape');
  return t;
}

const quePide = (v) =>
  v
    ? new Set(
        String(v)
          .split(',')
          .map((x) => x.trim())
          .filter(Boolean),
      )
    : null;
const FASES = quePide(siembra.fases);
const SOLO = quePide(siembra.soloReportes);
const fase = async (nombre, f) => {
  const numero = /^(\d+)\./.exec(nombre)?.[1];
  if (FASES && numero && !FASES.has(numero) && nombre !== SIEMPRE) return;
  try {
    await paso(nombre, f);
  } catch (e) {
    console.log(
      'FALLA',
      nombre,
      String(e?.message ?? e)
        .split('\n')
        .slice(0, 4)
        .join(' / '),
    );
    D.fallas.push(`${nombre}: ${String(e?.message ?? e).split('\n')[0]}`);
  }
};
const hoyIso = () => new Date(Date.now() - 6 * 3600_000).toISOString().slice(0, 10); // México (UTC−6) basta para el guion
const sumaDias = (iso, d) =>
  new Date(Date.parse(iso + 'T12:00:00Z') + d * 86400_000).toISOString().slice(0, 10);

async function conocida(p, cuerpo, quien) {
  const pantalla = await leer(p);
  const claves = cuerpo.columnas
    .filter((c) => quien !== 'sinCosto' || !COSTOS.has(c.clave))
    .map((c) => c.clave);
  const totales = {};
  for (const t of pantalla.totales) if (t.clave) totales[t.clave] = t.texto;
  return {
    totales,
    filas: pantalla.filas.map((f) => Object.fromEntries(claves.map((k, i) => [k, f[i]]))),
    filasN: pantalla.filas.length,
  };
}

export async function recorrer({ navegador, siembra: s }) {
  mkdirSync(SALIDA, { recursive: true });
  const P = s.personas;
  observado.datos.reportes = D;
  // IT-897: la siembra ya vendió; las partes que comparan contra esas ventas consultan este día, no «hoy».
  const venta = diaDeVenta();
  /** Abre un reporte; si el guion cruzó la medianoche, lo vuelve a consultar con el día de la venta (IT-897). */
  const abrirDelDia = async (p, quien, def, opciones = {}) => {
    const q = await abrir(p, quien, def, opciones);
    if (!venta.cruzo() || !(await p.getByLabel(/^Desde/).count())) return q;
    if (!D.cruzoMedianoche) {
      console.log(`El guion cruzó la medianoche: se consulta el ${venta.dia}, el día de la venta.`);
    }
    D.cruzoMedianoche = venta.dia;
    return consultar(
      p,
      quien,
      def,
      async () => {
        await p
          .getByLabel(/^Desde/)
          .first()
          .fill(venta.dia);
        await p
          .getByLabel(/^Hasta/)
          .first()
          .fill(venta.dia);
        await consultarYa(p);
      },
      { ...opciones, nota: `día de la venta (${venta.dia})` },
    );
  };
  const admin = await entrar(navegador, 'admin', P.admin);
  const a = admin.p;
  a.setDefaultTimeout(ESPERA_MS);
  let n = 0;
  const bajar = async (p, accion, etiqueta, formato, extra = {}) => {
    const [d] = await Promise.all([p.waitForEvent('download', { timeout: 40000 }), accion()]);
    const archivo = `${++n}-${d.suggestedFilename()}`;
    await d.saveAs(`${SALIDA}/${archivo}`);
    D.exportaciones.push({ etiqueta, formato, archivo, ...extra });
    return archivo;
  };

  // ---------------------------------------------------------------- 1. todos los reportes, con cada filtro, agrupación, orden y página
  let lista = [];
  await fase('1. La lista de reportes del administrador', async () => {
    lista = await aLaLista(a);
    D.lista = lista.map((x) => ({ reporte: x.reporte, titulo: x.titulo }));
    const grupos = await a.locator('section.grupo h3').allInnerTexts();
    D.estados['la lista se agrupa por tema'] = { ok: grupos.length >= 3, detalle: grupos };
    // El buscador de la lista.
    await a.getByLabel('Buscar un reporte').fill('cartera');
    D.estados['el buscador deja solo cartera'] = {
      ok: (await a.locator('a[data-reporte]').count()) === 1,
    };
    await a.getByLabel('Buscar un reporte').fill('');
    await foto(a, 'R01-lista-administrador');
  });

  for (const def of lista) {
    if (SOLO && !SOLO.has(def.reporte)) continue;
    await fase(`1. ${def.titulo}: abrir, filtros, agrupación, orden`, async () => {
      await aLaLista(a);
      let base = await abrir(a, 'admin', def);
      // Los que piden algo obligatorio que no es fecha (por ejemplo, días sin movimiento) no consultan solos.
      const obligatorios = def.filtros.filter(
        (f) => f.obligatorio && !['desde', 'hasta'].includes(f.clave) && f.tipo !== 'id',
      );
      if (!base || obligatorios.length) {
        for (const f of obligatorios)
          await a
            .getByLabel(new RegExp(`^${esc(f.titulo)}`))
            .first()
            .fill(f.tipo === 'entero' ? '30' : 'x');
        base = await consultar(a, 'admin', def, () => consultarYa(a), {
          nota: 'tras llenar lo obligatorio',
        });
      }
      await foto(a, `R02-${def.reporte}`);
      D.estados[`${def.reporte}: abre y consulta`] = {
        ok: base?.estado === 200,
        detalle: base?.estado,
      };
      // Cada filtro propio, uno por vez, partiendo del reporte recién abierto.
      for (const f of def.filtros) {
        if (
          ['desde', 'hasta', 'agrupar'].includes(f.clave) ||
          obligatorios.some((o) => o.clave === f.clave)
        )
          continue;
        if (f.tipo === 'id' && !f.conOpciones) continue;
        await a.getByRole('button', { name: 'Todos los reportes' }).click();
        await a.locator('a[data-reporte]').first().waitFor();
        await abrir(a, 'admin', def, { opcional: true });
        for (const o of obligatorios)
          await a
            .getByLabel(new RegExp(`^${esc(o.titulo)}`))
            .first()
            .fill('30');
        const ya = async (accion, nota) => consultar(a, 'admin', def, accion, { nota });
        if (f.conOpciones) {
          const { desde, hasta } = {
            desde: await a
              .getByLabel(/^Desde/)
              .first()
              .inputValue()
              .catch(() => ''),
            hasta: await a
              .getByLabel(/^Hasta/)
              .first()
              .inputValue()
              .catch(() => ''),
          };
          const enPantalla = await opcionesEnPantalla(a, f.titulo);
          D.opciones.push({
            quien: 'admin',
            reporte: def.reporte,
            filtro: f.clave,
            desde,
            hasta,
            enPantalla,
          });
          if (!enPantalla.length) {
            D.estados[`${def.reporte}/${f.clave}: el selector ofrece opciones`] = {
              ok: true,
              detalle: 'sin opciones: el filtro no tiene qué ofrecer hoy',
            };
            continue;
          }
          await ya(async () => {
            await elegir(a, f.titulo, 1);
            await consultarYa(a);
          }, `filtro ${f.clave}`);
        } else if (f.tipo === 'lista') {
          // Los selectores ofrecen «Todos» en la posición 0, salvo el tipo de antigüedad, que siempre lleva uno (IT-473): ahí se
          // elige primero el otro (`cobrar`) y luego el de partida.
          const posiciones =
            def.reporte === 'antiguedad' && f.clave === 'tipo'
              ? [1, 0]
              : (f.opciones ?? []).slice(0, 2).map((_, k) => k + 1);
          for (const i of posiciones) {
            await ya(async () => {
              await elegir(a, f.titulo, i);
              await consultarYa(a);
            }, `filtro ${f.clave}=${i}`);
          }
        } else if (f.tipo === 'logico') {
          await ya(async () => {
            await elegir(a, f.titulo, 'Sí');
            await consultarYa(a);
          }, `filtro ${f.clave}`);
        } else if (f.tipo === 'fecha') {
          await ya(async () => {
            await a
              .getByLabel(new RegExp(`^${esc(f.titulo)}`))
              .first()
              .fill(sumaDias(hoyIso(), -1));
            await consultarYa(a);
          }, `filtro ${f.clave}`);
        } else if (f.tipo === 'entero') {
          await ya(async () => {
            await a
              .getByLabel(new RegExp(`^${esc(f.titulo)}`))
              .first()
              .fill('7');
            await consultarYa(a);
          }, `filtro ${f.clave}`);
        } else {
          await ya(async () => {
            await a
              .getByLabel(new RegExp(`^${esc(f.titulo)}`))
              .first()
              .fill('RP-');
            await consultarYa(a);
          }, `filtro ${f.clave}`);
        }
      }
      // Agrupaciones.
      if (def.agrupaciones?.length) {
        await a.getByRole('button', { name: 'Todos los reportes' }).click();
        await a.locator('a[data-reporte]').first().waitFor();
        await abrir(a, 'admin', def, { opcional: true });
        for (let i = 0; i < def.agrupaciones.length; i++)
          await consultar(
            a,
            'admin',
            def,
            async () => {
              await elegir(
                a,
                def.filtros.find((x) => x.clave === 'agrupar')?.titulo ?? 'Agrupar por',
                i,
              );
              await consultarYa(a);
            },
            { nota: `agrupar ${def.agrupaciones[i]}` },
          );
      }
      // Orden desde el encabezado: ascendente, descendente y sin orden, en la primera columna que se deje ordenar.
      const botones = a.locator('thead th button.orden');
      if (
        (await botones.count()) > 1 &&
        (await a.locator('tbody tr:not([data-redondeo])').count()) > 1
      ) {
        for (let k = 0; k < 3; k++) {
          const q = await consultar(a, 'admin', def, () => botones.nth(1).click(), {
            nota: `orden por la 2.ª columna, clic ${k + 1}`,
          });
          if (q?.estado === 200) {
            const marca = (await leer(a)).orden[1] ?? 'none'; // sin orden, `aria-sort="none"` o ausente es lo mismo
            const esperado = ['ascending', 'descending', 'none'][k];
            if (marca !== esperado)
              D.discrepancias.push(`${def.reporte}: aria-sort ${marca}, esperado ${esperado}`);
          }
        }
      }
    });
  }

  // ---------------------------------------------------------------- 2. cifras conocidas
  const defDe = (r) => lista.find((x) => x.reporte === r);
  const tituloDe = (def, clave) => def.filtros.find((f) => f.clave === clave)?.titulo;
  const reabrir = async (p, quien, def) => {
    await aLaLista(p);
    return abrirDelDia(p, quien, def, { opcional: true });
  };
  const filtrado = async (p, quien, reporte, clave, texto, nota, conCosto = true) => {
    const def = defDe(reporte);
    await reabrir(p, quien, def);
    return consultar(
      p,
      quien,
      def,
      async () => {
        await elegir(p, tituloDe(def, clave), texto);
        await consultarYa(p);
      },
      { nota, conCosto },
    );
  };
  await fase(
    '2. Ventas, vendedores, cobros y cortes por caja o vendedor, contra lo que el guion vendió',
    async () => {
      let q = await filtrado(a, 'admin', 'ventas', 'cajaId', /Caja siete/, 'caja siete');
      D.conocidos.ventasC7 = await conocida(a, q.cuerpo, 'admin');
      await foto(a, 'R03-ventas-caja-siete');
      q = await filtrado(
        a,
        'admin',
        'vendedores',
        'vendedorId',
        /Cajero uno de reportes/,
        'vendedor R1',
      );
      D.conocidos.vendedoresR1 = await conocida(a, q.cuerpo, 'admin');
      q = await filtrado(a, 'admin', 'cobros', 'cajaId', /Caja siete/, 'caja siete');
      D.conocidos.cobrosC7 = await conocida(a, q.cuerpo, 'admin');
      q = await filtrado(a, 'admin', 'cortes', 'cajaId', /Caja siete/, 'caja siete');
      D.conocidos.cortesC7 = await conocida(a, q.cuerpo, 'admin');
      q = await filtrado(a, 'admin', 'cortes', 'cajaId', /Caja ocho/, 'caja ocho');
      const c8 = await conocida(a, q.cuerpo, 'admin');
      D.conocidos.cortesC8 = {
        ...c8,
        filaAbierta: c8.filas.find((f) => /abiert/i.test(f.estado ?? '')) ?? c8.filas[0],
      };
      await foto(a, 'R04-cortes-caja-ocho');
    },
  );
  await fase('2. Cartera y existencias del almacén propio', async () => {
    const dc = defDe('cartera');
    const q = await reabrir(a, 'admin', dc);
    const c = await conocida(a, q.cuerpo, 'admin');
    D.conocidos.cartera = {
      ...c,
      fila: c.filas.find((f) => /Clientela de Reportes/.test(f.cliente ?? '')),
    };
    await foto(a, 'R05-cartera');
    const q2 = await filtrado(
      a,
      'admin',
      'existencias',
      'almacenId',
      /Almacén de reportes/,
      'almacén propio',
    );
    D.conocidos.existenciasRep = await conocida(a, q2.cuerpo, 'admin');
    D.conocidos.existenciasRep.filas = q2.cuerpo.datos.length;
    await foto(a, 'R06-existencias-almacen-propio');
  });
  await fase('2. Márgenes del vendedor R1 con costo', async () => {
    const q = await filtrado(
      a,
      'admin',
      'margenes',
      'vendedorId',
      /Cajero uno de reportes/,
      'vendedor R1',
    );
    D.conocidos.margenesR1 = await conocida(a, q.cuerpo, 'admin');
    await foto(a, 'R07-margenes-con-costo');
  });

  // ---------------------------------------------------------------- 3. quien no tiene costos
  const sc = await entrar(navegador, 'sinCosto', P.sinCosto);
  sc.p.setDefaultTimeout(ESPERA_MS);
  await fase(
    '3. Sin costos: márgenes, existencias y utilidad nunca muestran costo ni margen',
    async () => {
      const L = await aLaLista(sc.p);
      D.permisos['sin costo: ve márgenes y existencias'] = {
        ok: ['margenes', 'existencias'].every((x) => L.some((r) => r.reporte === x)),
        detalle: L.map((r) => r.reporte),
      };
      for (const r of ['margenes', 'ventas-bajo-margen', 'existencias', 'sin-movimiento']) {
        const def = L.find((x) => x.reporte === r);
        if (!def) continue;
        await aLaLista(sc.p);
        const q0 = await abrirDelDia(sc.p, 'sinCosto', def, { conCosto: false, opcional: true });
        if (q0?.cuerpo) {
          const t = limpio(await sc.p.locator('main, body').first().innerText());
          const cabeceras = (await leer(sc.p)).titulos.join('|');
          D.sinCosto.textosConValor.push(
            ...['250.39', '58.15', '308.54', '349.6', '91.84', '91.85', '441.45']
              .filter((x) => t.includes(x))
              .map((x) => `${r}:${x}`),
          );
          if (/Costo|Margen/.test(cabeceras))
            D.sinCosto.textosConValor.push(`${r}: encabezados ${cabeceras}`);
        }
      }
      const def = L.find((x) => x.reporte === 'margenes');
      const q = await reabrir(sc.p, 'sinCosto', def);
      const q2 = await consultar(
        sc.p,
        'sinCosto',
        def,
        async () => {
          await elegir(sc.p, tituloDe(def, 'vendedorId'), /Cajero uno de reportes/);
          await consultarYa(sc.p);
        },
        { nota: 'vendedor R1', conCosto: false },
      );
      D.sinCosto.ventaSinImpuesto = (
        await conocida(sc.p, q2.cuerpo, 'sinCosto')
      ).totales.ventaSinImpuesto;
      const hay = q2.cuerpo.columnas.map((c) => c.clave);
      D.permisos['sin costo: las columnas del servidor y de la pantalla no traen costo'] = {
        ok: !hay.some((k) => COSTOS.has(k)),
        detalle: hay,
      };
      await foto(sc.p, 'R08-margenes-sin-costo');
      // Los filtros sin costo: «Margen» no se ofrece como orden: ningún encabezado de costo.
    },
  );

  // ---------------------------------------------------------------- 4. vendedora y cajero ven solo lo propio
  const vend = await entrar(navegador, 'vendedor', P.vendedor);
  vend.p.setDefaultTimeout(ESPERA_MS);
  await fase('4. La vendedora solo ve lo suyo', async () => {
    const L = await aLaLista(vend.p);
    D.permisos['vendedora: solo reportes de ventas'] = {
      ok:
        L.length > 0 &&
        L.every((r) =>
          [
            'ventas',
            'descuentos',
            'descuentos-autorizados',
            'devoluciones',
            'mas-vendidos',
            'vendedores',
          ].includes(r.reporte),
        ),
      detalle: L.map((r) => r.reporte),
    };
    const def = L.find((x) => x.reporte === 'ventas');
    const q = await abrirDelDia(vend.p, 'vendedor', def);
    D.conocidos.vendedoraVentas = await conocida(vend.p, q.cuerpo, 'vendedor');
    D.permisos['vendedora: no hay selector de vendedor'] = {
      ok:
        (await vend.p.getByRole('combobox', { name: 'Vendedor', exact: true }).count()) === 0 &&
        (await vend.p.getByLabel(/Buscar vendedor/i).count()) === 0,
    };
    await foto(vend.p, 'R09-ventas-vendedora');
    // Lo de otra persona, pedido a mano al servidor con su sesión: se niega.
    const otro = await api(
      s,
      P.vendedor,
      'GET',
      `/rep/ventas?desde=${venta.dia}&hasta=${venta.dia}&vendedorId=${P.r1.id}`,
    );
    D.permisos['vendedora: pedir el vendedor de otra persona al servidor es 403'] = {
      ok: otro.estado === 403,
      detalle: `${otro.estado} ${otro.cuerpo?.codigo ?? ''}`,
    };
  });
  const caj = await entrar(navegador, 'r1', P.r1);
  caj.p.setDefaultTimeout(ESPERA_MS);
  await fase('4. El cajero solo ve su caja', async () => {
    const L = await aLaLista(caj.p);
    D.permisos['cajero: solo cortes y cobros'] = {
      ok: L.length > 0 && L.every((r) => ['cortes', 'cobros'].includes(r.reporte)),
      detalle: L.map((r) => r.reporte),
    };
    const dc = L.find((x) => x.reporte === 'cobros');
    const q = await abrirDelDia(caj.p, 'r1', dc);
    D.conocidos.cajeroCobros = await conocida(caj.p, q.cuerpo, 'r1');
    D.permisos['cajero: no hay selector de cajero'] = {
      ok: (await caj.p.getByRole('combobox', { name: 'Cajero', exact: true }).count()) === 0,
    };
    await foto(caj.p, 'R10-cobros-cajero');
    const dcor = L.find((x) => x.reporte === 'cortes');
    const q2 = await reabrir(caj.p, 'r1', dcor);
    D.conocidos.cajeroCortes = { filas: q2.cuerpo.datos.length };
  });

  // ---------------------------------------------------------------- 5. sin permiso
  const nada = await entrar(navegador, 'sinPermiso', P.sinPermiso);
  nada.p.setDefaultTimeout(ESPERA_MS);
  await fase('5. Sin permiso: ni menú ni ruta', async () => {
    const enMenu = await nada.p.getByRole('link', { name: 'Reportes', exact: true }).count();
    D.permisos['sin permiso: el menú no ofrece Reportes'] = { ok: enMenu === 0, detalle: enMenu };
    await nada.p.evaluate(() => {
      history.pushState({}, '', '/reportes/ventas');
      dispatchEvent(new PopStateEvent('popstate'));
    });
    await nada.p.waitForTimeout(1200);
    const url = nada.p.url();
    const t = limpio(await nada.p.locator('body').innerText());
    const hayTabla = (await nada.p.locator('app-tabla-reporte').count()) > 0;
    D.permisos['sin permiso: la ruta directa no muestra reportes'] = {
      ok: !hayTabla && !/Importes en/.test(t),
      detalle: { url, texto: t.slice(0, 160) },
    };
    await foto(nada.p, 'R11-sin-permiso');
  });

  // ---------------------------------------------------------------- 6. exportar en línea
  await fase('6. Exportar en línea: hoja y PDF, con el archivo abierto', async () => {
    const def = defDe('ventas');
    await reabrir(a, 'admin', def);
    const q = await consultar(
      a,
      'admin',
      def,
      async () => {
        await elegir(a, tituloDe(def, 'cajaId'), /Caja siete/);
        await consultarYa(a);
      },
      { nota: 'para exportar' },
    );
    const titulos = q.cuerpo.columnas.map((c) => c.titulo);
    const vb = q.cuerpo.totales.ventaBruta;
    await bajar(
      a,
      () => a.locator('[data-exportar=xlsx]').click(),
      'ventas hoja en línea',
      'xlsx',
      { titulos, valores: [String(vb)], filasEsperadas: q.cuerpo.datos.length },
    );
    await a.waitForTimeout(500);
    await bajar(a, () => a.locator('[data-exportar=pdf]').click(), 'ventas PDF en línea', 'pdf', {
      titulos: [def.titulo],
      valoresPdf: [fmt('importe', vb).replace(/,/g, ',')],
    });
    const dc = defDe('cobros');
    await reabrir(a, 'admin', dc);
    const qc = await consultar(
      a,
      'admin',
      dc,
      async () => {
        await elegir(a, tituloDe(dc, 'cajaId'), /Caja siete/);
        await consultarYa(a);
      },
      { nota: 'para exportar' },
    );
    await bajar(
      a,
      () => a.locator('[data-exportar=xlsx]').click(),
      'cobros hoja en línea',
      'xlsx',
      {
        titulos: qc.cuerpo.columnas.map((c) => c.titulo),
        valores: [String(qc.cuerpo.totales.neto)],
        filasEsperadas: qc.cuerpo.datos.length,
      },
    );
  });
  await fase('6. Exportar en línea: existencias del almacén propio en PDF', async () => {
    const de = defDe('existencias');
    await reabrir(a, 'admin', de);
    await consultar(
      a,
      'admin',
      de,
      async () => {
        await elegir(a, tituloDe(de, 'almacenId'), /Almacén de reportes/);
        await consultarYa(a);
      },
      { nota: 'para exportar' },
    );
    await bajar(
      a,
      () => a.locator('[data-exportar=pdf]').click(),
      'existencias PDF en línea',
      'pdf',
      { titulos: [de.titulo], valoresPdf: ['208.66', '135.69', '344.35'] },
    );
  });
  await fase('6. Exportar en línea: márgenes con y sin costo', async () => {
    // Márgenes con costo (administrador) y sin costo (el archivo tampoco lo lleva).
    const dm = defDe('margenes');
    await reabrir(a, 'admin', dm);
    const qm = await consultar(
      a,
      'admin',
      dm,
      async () => {
        await elegir(a, tituloDe(dm, 'vendedorId'), /Cajero uno de reportes/);
        await consultarYa(a);
      },
      { nota: 'para exportar' },
    );
    const titulosDeCosto = qm.cuerpo.columnas
      .filter((c) => COSTOS.has(c.clave))
      .map((c) => c.titulo);
    const titulosDeVenta = qm.cuerpo.columnas
      .filter((c) => !COSTOS.has(c.clave))
      .map((c) => c.titulo);
    await bajar(
      a,
      () => a.locator('[data-exportar=xlsx]').click(),
      'márgenes hoja con costo',
      'xlsx',
      { titulos: [...titulosDeVenta, ...titulosDeCosto], valores: ['250.39', '58.15'] },
    );
    await bajar(
      a,
      () => a.locator('[data-exportar=pdf]').click(),
      'márgenes PDF con costo',
      'pdf',
      { titulos: [dm.titulo], valoresPdf: ['250.39'] },
    );
    const dmc = (await aLaLista(sc.p)).find((x) => x.reporte === 'margenes');
    await abrirDelDia(sc.p, 'sinCosto', dmc, { conCosto: false, opcional: true });
    await consultar(
      sc.p,
      'sinCosto',
      dmc,
      async () => {
        await elegir(sc.p, tituloDe(dmc, 'vendedorId'), /Cajero uno de reportes/);
        await consultarYa(sc.p);
      },
      { nota: 'para exportar', conCosto: false },
    );
    const prohibidos = [...titulosDeCosto, '250.3926', '58.1541', '308.5467'];
    await bajar(
      sc.p,
      () => sc.p.locator('[data-exportar=xlsx]').click(),
      'márgenes hoja sin costo',
      'xlsx',
      { titulos: titulosDeVenta, prohibidos },
    );
    await bajar(
      sc.p,
      () => sc.p.locator('[data-exportar=pdf]').click(),
      'márgenes PDF sin costo',
      'pdf',
      { titulos: [dmc.titulo], prohibidos },
    );
    await foto(a, 'R12-exportado-en-linea');
  });

  // ---------------------------------------------------------------- 7. periodo largo y segundo plano
  await fase(
    '7. Periodo de 60 días con paginación; periodo excedido y exportación en segundo plano',
    async () => {
      const def = defDe('ventas');
      await reabrir(a, 'admin', def);
      const q = await consultar(
        a,
        'admin',
        def,
        async () => {
          await a
            .getByLabel(/^Desde/)
            .first()
            .fill(sumaDias(hoyIso(), -59));
          await a
            .getByLabel(/^Hasta/)
            .first()
            .fill(hoyIso());
          await consultarYa(a);
        },
        { nota: '60 días por día' },
      );
      // Desde IT-1338 (DEC-346), agrupado por día solo trae los días con venta: el recorrido no inventa filas. Se compara el
      // total con lo que la pantalla muestra y se prueba Siguiente solo si hay más de 50; si no, la paginación queda cubierta
      // por las pruebas del componente de tabla (bibliotecas/ui) y el botón debe estar deshabilitado.
      const total = q.cuerpo?.total ?? 0;
      const enPantalla = q.pantalla?.filas.length ?? 0;
      const conPaginas = total > 50;
      D.estados['60 días por día: una fila por cada día con venta (sin días vacíos)'] = {
        ok:
          total >= 1 &&
          (q.cuerpo?.datos.length ?? -1) === Math.min(total, 50) &&
          enPantalla === Math.min(total, 50),
        detalle: { total, filas: enPantalla },
      };
      if (conPaginas) {
        const q2 = await consultar(a, 'admin', def, () => a.locator('[data-siguiente]').click(), {
          nota: 'página 2',
        });
        D.estados['página 2 trae las filas restantes'] = {
          ok: q2.pantalla.filas.length === Math.min(total - 50, 50) && q2.cuerpo.pagina === 2,
          detalle: q2.pantalla.filas.length,
        };
        await foto(a, 'R13-ventas-60-dias-pagina-2');
      } else {
        const deshabilitado = await a.locator('[data-siguiente]').isDisabled();
        D.estados['con 50 filas o menos, Siguiente está deshabilitado'] = {
          ok: deshabilitado,
          detalle: { total, deshabilitado },
        };
      }
      // Se baja el máximo en línea a un día: lo largo se exporta.
      const baja = await ponerParametro(s, 'rep.periodo_maximo_dias', '1');
      D.estados['se bajó rep.periodo_maximo_dias a 1'] = {
        ok: baja.estado === 200,
        detalle: baja.texto.slice(0, 200),
      };
      observado.esperadoConsola = /\b422 \(Unprocessable/;
      const largo = await consultar(
        a,
        'admin',
        def,
        async () => {
          await a
            .getByLabel(/^Desde/)
            .first()
            .fill(sumaDias(hoyIso(), -3));
          await a
            .getByLabel(/^Hasta/)
            .first()
            .fill(hoyIso());
          await consultarYa(a);
        },
        { nota: 'periodo excedido' },
      );
      const aviso = limpio(
        await a
          .locator('[data-error]')
          .innerText()
          .catch(() => ''),
      );
      D.estados['periodo excedido: texto claro y botón Exportar'] = {
        ok:
          largo.estado === 422 &&
          /rep\.periodo/.test(largo.cuerpo?.codigo ?? '') &&
          !/rep\.periodo\./.test(aviso) &&
          (await a.locator('[data-exportar-excedido]').count()) === 1,
        detalle: { estado: largo.estado, codigo: largo.cuerpo?.codigo, aviso },
      };
      await foto(a, 'R14-periodo-excedido');
      // Exportar desde el aviso: 202 y panel «Mis exportaciones».
      await a.locator('[data-exportar-excedido]').click();
      await a.getByRole('region', { name: 'Mis exportaciones' }).waitFor();
      await foto(a, 'R15-mis-exportaciones-en-curso');
      await a.locator('[data-descargar]').first().waitFor({ timeout: 60000 });
      const titulos = q.cuerpo.columnas.map((c) => c.titulo);
      // Desde IT-1338 (DEC-346) la hoja trae solo los días con venta de esos 4: se cuentan en la consulta de 60 días (la fila
      // del día lleva su fecha). Si ninguna celda trae la fecha en ese formato, se pide al menos el día de hoy, que sí tiene venta.
      const ultimos4 = [-3, -2, -1, 0].map((d) => sumaDias(hoyIso(), d));
      const diasConVenta = (q.cuerpo.datos ?? []).filter((fila) =>
        Object.values(fila).some((v) => ultimos4.some((d) => String(v).startsWith(d))),
      ).length;
      await bajar(
        a,
        () => a.locator('[data-descargar]').first().click(),
        'ventas hoja en segundo plano (4 días)',
        'xlsx',
        { titulos, filasEsperadas: diasConVenta || 1 },
      );
      D.estados['el panel avisa que está lista'] = {
        ok: /está lista/.test(limpio(await a.locator('[data-anuncio]').innerText())),
        detalle: limpio(await a.locator('[data-anuncio]').innerText()),
      };
      await foto(a, 'R16-mis-exportaciones-lista');
      await a.keyboard.press('Escape');
      await a.getByRole('region', { name: 'Mis exportaciones' }).waitFor({ state: 'detached' });
      // El PDF también, en segundo plano.
      await a.locator('[data-exportar=pdf]').click();
      await a.getByRole('region', { name: 'Mis exportaciones' }).waitFor();
      await a
        .locator('li.exportacion[data-estado=lista]')
        .nth(0)
        .waitFor({ timeout: 60000 })
        .catch(() => {});
      await a.waitForFunction(
        () => document.querySelectorAll('li.exportacion[data-estado=lista]').length >= 2,
        null,
        { timeout: 60000 },
      );
      const pdfDe = a
        .locator('li.exportacion[data-estado=lista]')
        .filter({ hasText: 'PDF' })
        .locator('[data-descargar]')
        .first();
      await bajar(a, () => pdfDe.click(), 'ventas PDF en segundo plano (4 días)', 'pdf', {
        titulos: [def.titulo],
      });
      await a.keyboard.press('Escape');
      observado.esperadoConsola = null;
      const bit = await api(
        s,
        s.adminDeApi,
        'GET',
        `/core/bitacora?desde=${sumaDias(hoyIso(), -1)}T00:00:00Z&hasta=${sumaDias(hoyIso(), 1)}T23:59:59Z&pagina=1&tamano=50`,
      );
      D.estados['la bitácora conoce las exportaciones'] = {
        ok: bit.estado === 200 && /rep\.exportacion|rep\.reporte|exportaci/i.test(bit.texto),
        detalle: `${bit.estado} ${String(bit.texto).slice(0, 300)}`,
      };
    },
  );

  // ---------------------------------------------------------------- 8. solo teclado
  await fase('8. Solo teclado: filtros, consulta, tabla, página y panel', async () => {
    const sube = await ponerParametro(s, 'rep.periodo_maximo_dias', '93');
    D.estados['el máximo en línea vuelve a 93'] = {
      ok: sube.estado === 200,
      detalle: sube.texto.slice(0, 200),
    };
    const def = defDe('ventas');
    await aLaLista(a);
    await a
      .locator('a[data-reporte]')
      .filter({ has: a.locator('strong', { hasText: new RegExp(`^${esc(def.titulo)}$`) }) })
      .first()
      .focus();
    const esperaAbrir = a.waitForResponse(esConsulta('ventas'), { timeout: ESPERA_MS * 2 });
    await a.keyboard.press('Enter');
    await esperaAbrir;
    await asentar(a);
    const nombreActivo = () =>
      a.evaluate(() => {
        const e = document.activeElement;
        return `${e?.tagName}|${e?.getAttribute('aria-label') ?? e?.textContent?.trim().slice(0, 30) ?? ''}|${e?.id ?? ''}`;
      });
    const tabHasta = async (re, max = 40) => {
      for (let i = 0; i < max; i++) {
        await a.keyboard.press('Tab');
        if (
          re.test(await nombreActivo()) ||
          (await a.evaluate(
            (x) => new RegExp(x).test(document.activeElement?.labels?.[0]?.textContent ?? ''),
            re.source,
          ))
        )
          return true;
      }
      return false;
    };
    await a.locator('#titulo-reporte').evaluate((e) => {
      e.tabIndex = -1;
      e.focus();
    });
    const llegoADesde = await tabHasta(/Desde/);
    const hoy = hoyIso();
    await a.keyboard.press('Control+A');
    await a.keyboard.type(sumaDias(hoy, -59));
    const llegoAHasta = await tabHasta(/Hasta/);
    await a.keyboard.press('Control+A');
    await a.keyboard.type(hoy);
    const res = a.waitForResponse(esConsulta('ventas'), { timeout: ESPERA_MS * 2 });
    await a.keyboard.press('Enter');
    const rq = await res;
    await asentar(a);
    D.teclado['Tab llega a Desde y Hasta y Enter consulta'] = {
      ok: llegoADesde && llegoAHasta && rq.status() === 200 && /desde=/.test(rq.url()),
      detalle: { llegoADesde, llegoAHasta, url: rq.url() },
    };
    const llegoATabla = await tabHasta(/tabla desplazable|ventas/i, 60);
    // Antes de la primera fila están los botones de orden de cada encabezado: se pasa por ellos con Tab, como haría la persona.
    let enFila = false;
    for (let i = 0; i < 20 && !enFila; i++) {
      await a.keyboard.press('Tab');
      enFila = await a.evaluate(() => document.activeElement?.matches('tr[data-fila]') ?? false);
    }
    // Desde IT-1338 (DEC-346) la consulta trae solo los días con venta: las flechas y AvPág se prueban si hay con qué.
    const totalTeclado = (await rq.json().catch(() => null))?.total ?? 0;
    let fila2 = null;
    if (totalTeclado >= 2) {
      await a.keyboard.press('ArrowDown');
      fila2 = await a.evaluate(() => document.activeElement?.getAttribute('data-fila'));
    }
    let urlPagina = null;
    if (totalTeclado > 50) {
      const pag = a.waitForResponse(esConsulta('ventas'), { timeout: ESPERA_MS * 2 });
      await a.keyboard.press('PageDown');
      urlPagina = (await pag).url();
      await asentar(a);
    }
    D.teclado['la tabla se recorre con flechas y AvPág cambia de página (si hay más de una)'] = {
      ok:
        llegoATabla &&
        enFila &&
        (totalTeclado < 2 || fila2 === '1') &&
        (totalTeclado <= 50 || /pagina=2/.test(urlPagina ?? '')),
      detalle: { llegoATabla, enFila, totalTeclado, fila2, url: urlPagina },
    };
    // Encabezado ordenable con Enter y panel con Esc: el foco regresa al botón.
    await a.locator('[data-mis-exportaciones]').focus();
    await a.keyboard.press('Enter');
    await a.getByRole('region', { name: 'Mis exportaciones' }).waitFor();
    await a.keyboard.press('Escape');
    await a.getByRole('region', { name: 'Mis exportaciones' }).waitFor({ state: 'detached' });
    const foco = await a.evaluate(
      () => document.activeElement?.hasAttribute('data-mis-exportaciones') ?? false,
    );
    D.teclado['Esc cierra el panel y el foco regresa al botón'] = { ok: foco, detalle: foco };
    await foto(a, 'R17-teclado');
  });

  // ---------------------------------------------------------------- 9. cortes de red
  await fase('9. Un corte de red al consultar y otro al exportar', async () => {
    observado.redCortadaAposta = true;
    const def = defDe('ventas');
    await reabrir(a, 'admin', def);
    await a
      .getByLabel(/^Desde/)
      .first()
      .fill(hoyIso());
    let cortada = false;
    await admin.ctx.route('**/api/v1/rep/ventas?*', async (route) => {
      if (!cortada && !/formato=/.test(route.request().url())) {
        cortada = true;
        return route.abort('connectionreset');
      }
      return route.continue();
    });
    await a.locator('[data-consultar]').click();
    await a.locator('[data-error]').waitFor();
    const textoError = limpio(await a.locator('[data-error]').innerText());
    const conservo =
      (await a
        .getByLabel(/^Desde/)
        .first()
        .inputValue()) === hoyIso();
    const sinCifras = (await a.locator('app-tabla-reporte').count()) === 0;
    await foto(a, 'R18-corte-de-red-consultando');
    const rec = a.waitForResponse(esConsulta('ventas'), { timeout: ESPERA_MS * 2 });
    await a.locator('[data-reintentar]').click();
    const rr = await rec;
    await asentar(a);
    D.red[
      'consultar: el aviso es claro, conserva los filtros, no muestra cifras y reintentar trae la tabla'
    ] = {
      ok:
        cortada &&
        conservo &&
        sinCifras &&
        rr.status() === 200 &&
        (await a.locator('app-tabla-reporte').count()) === 1 &&
        !/ERR_|fetch|undefined/.test(textoError),
      detalle: { cortada, conservo, sinCifras, textoError, estado: rr.status() },
    };
    await admin.ctx.unroute('**/api/v1/rep/ventas?*');
    observado.redCortadaAposta = false;
  });
  await fase('9. Un corte de red al exportar', async () => {
    observado.redCortadaAposta = true;
    // Exportar: el servidor responde y la respuesta se pierde; repetir no duplica ni falla.
    let cortada2 = false;
    await admin.ctx.route('**/api/v1/rep/ventas?*formato=xlsx*', async (route) => {
      if (!cortada2) {
        cortada2 = true;
        await route.fetch();
        return route.abort('connectionreset');
      }
      return route.continue();
    });
    await a.locator('[data-exportar=xlsx]').click();
    await a.locator('[data-error]').waitFor();
    const textoExp = limpio(await a.locator('[data-error]').innerText());
    await foto(a, 'R19-corte-de-red-exportando');
    const archivo = await bajar(
      a,
      () => a.locator('[data-exportar=xlsx]').click(),
      'ventas hoja tras el corte',
      'xlsx',
      { titulos: [] },
    );
    D.red['exportar: el aviso es claro y al repetir llega el archivo'] = {
      ok: cortada2 && Boolean(archivo) && !/ERR_|fetch|undefined/.test(textoExp),
      detalle: { cortada2, textoExp },
    };
    await admin.ctx.unroute('**/api/v1/rep/ventas?*formato=xlsx*');
    observado.redCortadaAposta = false;
  });

  // ---------------------------------------------------------------- 10. módulo deshabilitado
  await fase('10. Con el módulo de reportes deshabilitado', async () => {
    const d = await api(s, s.adminDeApi, 'POST', '/core/modulos/rep/deshabilitar');
    const api403 = await api(s, P.admin, 'GET', '/rep');
    D.permisos['módulo deshabilitado: GET /rep responde 403 core.modulo.deshabilitado'] = {
      ok:
        d.estado < 300 &&
        api403.estado === 403 &&
        api403.cuerpo?.codigo === 'core.modulo.deshabilitado',
      detalle: { deshabilitar: d.estado, rep: api403.estado, codigo: api403.cuerpo?.codigo },
    };
    observado.esperadoConsola = /\b403 \(Forbidden\)/;
    // La lista que ya estaba en pantalla no se vuelve a pedir: se sale a otra sección y se vuelve a Reportes, como haría la persona.
    await irA(a, 'Clientes');
    await a.waitForTimeout(500);
    await irA(a, 'Reportes').catch(() => {});
    await a.waitForTimeout(1500);
    let t = limpio(await a.locator('body').innerText());
    const enRiel = await a.getByRole('link', { name: 'Reportes', exact: true }).count();
    const detalle = { enRiel, texto: t.slice(0, 400) };
    await foto(a, 'R20-modulo-deshabilitado');
    D.permisos['módulo deshabilitado: la pantalla lo dice en palabras, sin códigos ni cifras'] = {
      ok:
        !/core\.modulo|rep\.|undefined|\bnull\b/.test(t) &&
        !(await a.locator('app-tabla-reporte').count()) &&
        (!enRiel || /no está|deshabilit|no disponible|sin reportes|módulo/i.test(t)),
      detalle,
    };
    observado.esperadoConsola = null;
    await api(s, s.adminDeApi, 'POST', '/core/modulos/rep/habilitar');
  });

  // Lo que las fases cambian en el servidor vuelve a su valor aunque una fase falle o no se corra (el entorno puede reutilizarse).
  await ponerParametro(s, 'rep.periodo_maximo_dias', '93').catch(() => {});
  await api(s, s.adminDeApi, 'POST', '/core/modulos/rep/habilitar').catch(() => {});
  D.terminado = D.fallas.length === 0;
  D.pendiente = D.fallas;
  for (const x of [admin, sc, vend, caj, nada])
    await sinDesbordeHorizontal(x.p, 'fin').catch(() => {});
}
