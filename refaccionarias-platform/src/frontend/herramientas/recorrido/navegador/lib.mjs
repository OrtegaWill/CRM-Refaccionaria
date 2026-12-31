// Utilidades del guion del navegador (corre DENTRO del contenedor de Playwright; ver recorrido.mjs). Sin dependencias del proyecto.
import { chromium } from 'playwright-core';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';

export const siembra = JSON.parse(readFileSync('/pw/siembra.json', 'utf8'));
export const base = siembra.api.replace('/api/v1', '');

/** Lo observado mientras se recorre: errores de consola, 5xx, desbordes y todo lo que el orquestador comprobará después. */
const paginas = [];
export const observado = {
  consola: [],
  http5xx: [],
  desbordes: [],
  tapados: [],
  respuestas404: [],
  datos: {},
  tiempos: [],
  ultimas: [], // las últimas peticiones de red de todas las personas, para decir la causa de una espera que se agotó
};

/** El 404 de `GET /pos/turnos/actual` («sin turno abierto») es esperado: no es un error (SPEC-POS-001 §5.1). */
const esperado404 = (url) => /\/pos\/turnos\/actual$/.test(url);

/** La dirección del recurso de un mensaje de consola, sin el origen: dice qué petición dio el 4xx. */
export const deDonde = (m) => (m.location()?.url ?? '').replace(base, '').slice(0, 160);

export async function lanzar() {
  return chromium.launch({ args: ['--no-sandbox'] });
}

/** Una sesión de navegador de una persona: contexto propio (su almacenamiento) y una página, a 1280×720. */
export async function entrar(b, nombre, usuario) {
  const ctx = await b.newContext({ viewport: { width: 1280, height: 720 }, locale: 'es-MX' });
  const p = await ctx.newPage();
  p.on('console', (m) => {
    // El navegador registra como error de consola toda respuesta 4xx de red: se descuenta la esperada.
    // Se descuentan el 404 esperado (sin turno), el 428 de la autorización (parte del flujo) y la caída de red que el propio guion provoca en el paso C.
    const provocado = observado.redCortadaAposta && /ERR_CONNECTION_RESET/.test(m.text());
    if (
      m.type() === 'error' &&
      !/\b404 \(Not Found\)|\b428 \(Precondition Required\)/.test(m.text()) &&
      !provocado &&
      !(observado.conflictoAposta && /\b409 \(Conflict\)/.test(m.text())) &&
      !(observado.esperadoConsola && observado.esperadoConsola.test(m.text()))
    )
      observado.consola.push({ quien: nombre, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien: nombre, texto: 'pageerror: ' + String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r.url().replace(base, '');
    observado.ultimas.push(`${nombre} ${r.request().method()} ${r.status()} ${u.slice(0, 140)}`);
    if (observado.ultimas.length > 400) observado.ultimas.splice(0, 200);
    if (r.status() >= 500) observado.http5xx.push({ quien: nombre, estado: r.status(), url: u });
    if (r.status() === 404 && !esperado404(u))
      observado.respuestas404.push({ quien: nombre, url: u });
  });
  paginas.push({ nombre, p });
  await p.goto(base + '/');
  await p.getByLabel('Usuario').fill(usuario.acceso);
  await p.getByLabel('Contraseña').fill(usuario.contrasena);
  await p.getByRole('button', { name: 'Entrar' }).click();
  await p.locator('app-tablero-de-inicio h1').waitFor(); // Inicio del diseño 2026-12
  return { ctx, p, nombre };
}

/** Una página abierta fuera de `entrar` (el primer acceso con contraseña temporal): también deja captura y HTML si el paso falla. */
export const registrar = (nombre, p) => paginas.push({ nombre, p });

export const texto = async (p, n = 1500) => (await p.locator('body').innerText()).slice(0, n);
export const limpio = (t) => t.replace(/\s+/g, ' ').trim();

/** Hay desplazamiento horizontal si el documento es más ancho que la ventana. */
export async function sinDesbordeHorizontal(p, donde) {
  const r = await p.evaluate(() => ({
    ancho: document.documentElement.scrollWidth,
    ventana: document.documentElement.clientWidth,
  }));
  if (r.ancho > r.ventana) observado.desbordes.push({ donde, ...r });
  // IT-054: un panel o diálogo tampoco se desplaza de lado (el contenido quedaría pegado al borde, como en el panel de devolución).
  const lateral = await p.evaluate(() =>
    [...document.querySelectorAll('[role=dialog], [role=dialog] *')]
      .filter((e) => {
        const o = getComputedStyle(e).overflowX;
        // Diseño 2026-12: `.tabla-desplazable` es un marco que se desplaza de lado a propósito (IT-1229); no es un panel que se salga.
        return (
          (o === 'auto' || o === 'scroll') &&
          !e.classList.contains('tabla-desplazable') &&
          (e.scrollWidth > e.clientWidth + 1 || e.scrollLeft > 0)
        );
      })
      .map((e) => {
        const nombra = (x) => `${x.tagName.toLowerCase()}.${String(x.className).slice(0, 40)}`;
        // Los primeros descendientes que se salen por la derecha: son los que ensanchan el panel.
        const borde = e.getBoundingClientRect().left + e.clientWidth;
        const anchos = [...e.querySelectorAll('*')]
          .filter((x) => x.getBoundingClientRect().right > borde + 1)
          .slice(0, 6)
          .map((x) => `${nombra(x)}=${Math.round(x.getBoundingClientRect().width)}`);
        return `${nombra(e)} ${e.scrollWidth}>${e.clientWidth} [${anchos.join(', ')}]`;
      }),
  );
  if (lateral.length)
    observado.desbordes.push({ donde: `${donde}: desplazamiento lateral en un panel`, lateral });
  await sinBotonesTapados(p, donde);
}

/**
 * IT-054: ningún botón visible queda fuera de la ventana por los lados ni tapado por otro elemento (una columna de acciones
 * cortada deja el botón a la vista pero imposible de pulsar). Los que están fuera por abajo o por arriba se desplazan: no cuentan.
 */
export async function sinBotonesTapados(p, donde) {
  await p.waitForTimeout(400); // un panel que entra deslizándose aún no está en su lugar
  const malos = await p.evaluate(() => {
    const ancho = document.documentElement.clientWidth;
    const alto = document.documentElement.clientHeight;
    const salida = [];
    for (const b of document.querySelectorAll('button, a[href], [role=button]')) {
      const r = b.getBoundingClientRect();
      const e = getComputedStyle(b);
      if (r.width < 2 || r.height < 2 || e.visibility === 'hidden' || e.display === 'none')
        continue;
      if (b.closest('[aria-hidden=true], [inert]')) continue;
      if (b.closest('details:not([open])')) continue; // plegado: no se ve
      const nombre = (b.getAttribute('aria-label') || b.textContent || '').trim().slice(0, 40);
      // Una tabla ancha se desplaza de lado dentro de su región: lo que queda fuera de la parte visible de ese contenedor se alcanza desplazando.
      let enRegionConScroll = false;
      for (let a = b.parentElement; a && a !== document.body; a = a.parentElement) {
        const o = getComputedStyle(a).overflowX;
        if ((o === 'auto' || o === 'scroll') && a.scrollWidth > a.clientWidth + 1)
          enRegionConScroll = true;
      }
      if (enRegionConScroll && (r.right > ancho + 1 || r.left < -1)) continue;
      if (r.right > ancho + 1 || r.left < -1) {
        salida.push({
          nombre,
          motivo: 'fuera por el lado',
          izq: Math.round(r.left),
          der: Math.round(r.right),
        });
        continue;
      }
      const cx = r.left + r.width / 2;
      const cy = r.top + r.height / 2;
      if (cy < 0 || cy > alto) continue;
      // Lo que se desplaza dentro de su área (fuera de la parte visible del contenedor con scroll) se alcanza desplazando.
      let recortadoPorScroll = false;
      for (let a = b.parentElement; a && a !== document.body; a = a.parentElement) {
        const o = getComputedStyle(a).overflowY;
        if (o !== 'visible' && a.scrollHeight > a.clientHeight + 1) {
          const ar = a.getBoundingClientRect();
          if (r.top < ar.top - 1 || r.bottom > ar.bottom + 1) recortadoPorScroll = true;
        }
      }
      if (recortadoPorScroll) continue;
      const arriba = document.elementFromPoint(cx, cy);
      // Un encabezado fijo del panel que se queda encima mientras el contenido se desplaza no tapa nada: se desplaza.
      let fijo = false;
      for (let a = arriba; a && a !== document.body; a = a.parentElement)
        if (['sticky', 'fixed'].includes(getComputedStyle(a).position)) fijo = true;
      if (arriba && !fijo && arriba !== b && !b.contains(arriba) && !arriba.contains(b))
        salida.push({
          nombre,
          motivo: 'tapado o cortado',
          por: arriba.tagName.toLowerCase() + '.' + String(arriba.className).slice(0, 30),
        });
    }
    return salida;
  });
  for (const m of malos) observado.tapados.push({ donde, ...m });
}

/** Captura en tema claro y en oscuro (la clase del elemento raíz, igual que el selector de tema) y revisa el desborde. */
export async function foto(p, nombre, dir = '/fotos') {
  await sinDesbordeHorizontal(p, nombre);
  for (const [carpeta, clase] of [
    ['claro', 'theme-light'],
    ['oscuro', 'theme-dark'],
  ]) {
    await p.evaluate((c) => {
      const l = document.documentElement.classList;
      l.remove('theme-light', 'theme-dark');
      l.add(c);
    }, clase);
    await p.waitForTimeout(700); // las transiciones de color terminan: sin esto la captura sale a medio cambiar
    mkdirSync(`${dir}/${carpeta}`, { recursive: true });
    await p.screenshot({ path: `${dir}/${carpeta}/${nombre}.png` });
  }
  await p.evaluate(() => {
    const l = document.documentElement.classList;
    l.remove('theme-dark');
    l.add('theme-light');
  });
}

export async function paso(nombre, f) {
  const t0 = Date.now();
  console.log('>>', nombre);
  try {
    await f();
  } catch (e) {
    // Al fallar, deja lo que cada persona tenía en pantalla (captura y HTML) para entender por qué.
    for (const { nombre: quien, p } of paginas) {
      await p.screenshot({ path: `/fotos/fallo-${quien}.png` }).catch(() => {});
      const html = await p.content().catch(() => '');
      writeFileSync(`/fotos/fallo-${quien}.html`, html);
      writeFileSync(
        `/fotos/fallo-${quien}.txt`,
        `${nombre}\n${p.url()}\n${String(e?.message ?? e).slice(0, 1500)}\n\n` +
          (
            await p
              .locator('body')
              .innerText()
              .catch(() => '')
          ).slice(0, 3000),
      );
      const sonda = await p
        .evaluate(() => {
          const f = document.querySelector('[role=row].fila:not(.encabezado)');
          const v = document.querySelector('cdk-virtual-scroll-viewport');
          const r = (e) => (e ? JSON.stringify(e.getBoundingClientRect()) : null);
          const c = (e) =>
            e
              ? (({ opacity, visibility, display, color, overflow }) => ({
                  opacity,
                  visibility,
                  display,
                  color,
                  overflow,
                }))(getComputedStyle(e))
              : null;
          const cadena = [];
          for (let e = v; e && e !== document.body; e = e.parentElement) {
            const s = getComputedStyle(e);
            cadena.push(
              `${e.tagName.toLowerCase()}.${e.className} display=${s.display} h=${s.height} minH=${s.minHeight} flex=${s.flex}`,
            );
          }
          return {
            cadena,
            fila: r(f),
            filaEstilo: c(f),
            viewport: r(v),
            viewportEstilo: c(v),
            scrollTop: v?.scrollTop,
          };
        })
        .catch(() => null);
      writeFileSync(`/fotos/fallo-${quien}-sonda.json`, JSON.stringify(sonda, null, 1));
    }
    throw e;
  }
  observado.tiempos.push({ nombre, ms: Date.now() - t0 });
}

/** Navega con clics (nunca `page.goto`, que perdería la sesión): sección del menú y, si se pide, su subsección. */
export async function irA(p, seccion, subseccion) {
  await p.getByRole('link', { name: seccion, exact: true }).first().click();
  if (!subseccion) return;
  // Con el mismo nombre en el riel y en las pestañas (Compras > Compras), se espera a que existan las pestañas: si no, el clic cae en el riel.
  const enlaces = p.getByRole('link', { name: subseccion, exact: true });
  const esperados = seccion === subseccion ? 2 : 1;
  const cuantos = ([n, q]) =>
    [...document.querySelectorAll('a')].filter((a) => a.textContent.trim() === n).length >= q;
  // Diseño 2026-12: las subsecciones que no son pestaña están en «Más opciones»; se abre si el enlace no está a la vista.
  await p.waitForFunction(
    ([n, q]) =>
      [...document.querySelectorAll('a')].filter((a) => a.textContent.trim() === n).length >= q ||
      !!document.querySelector('[data-mas-opciones]'),
    [subseccion, esperados],
  );
  // Al pulsar la sección se vuelve a su raíz y de ahí a la primera subsección: mientras tanto, la pestaña de una subsección de
  // «Más opciones» que estaba abierta sigue a la vista y desaparece al terminar. Si el clic cae en ella, se reintenta.
  // Además, al pasar de una sección con «Más opciones» (Ventas) a otra sin él (Caja), el botón de la anterior puede seguir un
  // instante y desprenderse al hacer clic: cada intento usa tiempos cortos y vuelve a mirar la página.
  for (let intento = 1; ; intento++) {
    try {
      if (!(await p.evaluate(cuantos, [subseccion, esperados]))) {
        const mas = p.locator('[data-mas-opciones]');
        if ((await mas.count()) && !(await p.locator('[data-menu-mas]').count()))
          await mas.first().click({ timeout: 2000 });
      }
      await p.waitForFunction(cuantos, [subseccion, esperados], { timeout: 5000 });
      await enlaces.last().click({ timeout: 5000 });
      return;
    } catch (e) {
      if (intento >= 5) throw e;
      await p.waitForTimeout(300);
    }
  }
}

/**
 * Enciende «Ver 50 filas» (DEC-255). Apagado, la página trae solo las filas que caben en la ventana y lo buscado puede quedar en
 * otra página. La preferencia es de toda la sesión; `check` no la apaga si ya estaba encendida.
 */
export async function ver50(p) {
  await p.locator('[data-ver-50]').check();
  await p.waitForLoadState('networkidle').catch(() => {});
}

/** El autorizador escribe su acceso, su contraseña y el motivo en la terminal de quien pide (diálogo del 428 de CORE). */
export async function autorizarAqui(p, autorizador, motivo) {
  await p.getByLabel('Acceso del autorizador').waitFor();
  await p.getByLabel('Acceso del autorizador').fill(autorizador.acceso);
  await p.getByLabel('Contraseña del autorizador').fill(autorizador.contrasena);
  await p.getByLabel('Motivo (obligatorio)').fill(motivo);
  // IT-052: con el diálogo lleno el botón de autorizar sigue a la vista (720 px) sin desplazar la página.
  const caja = await p.locator('[data-autorizar]').boundingBox();
  const alto = p.viewportSize()?.height ?? 720;
  if (!caja || caja.y < 0 || caja.y + caja.height > alto)
    observado.desbordes.push({ donde: 'botón de autorizar fuera de la ventana', caja, alto });
}
