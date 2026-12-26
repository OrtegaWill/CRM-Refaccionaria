// Guion del rediseño 2026-12 (prototipo aprobado): Caja, Ventas, Existencias, Compras, Catálogo, Crédito, Clientes, Seguimiento, Reportes, Administración y Taller, pantalla por pantalla, en
// computadora (1280×720) y en celular (390×844). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Solo mira y usa
// filtros (nunca guarda, cobra ni borra nada) y anota lo que ve; las comprobaciones las hace `rediseno.mjs` del orquestador.
// Nunca `page.goto`.
import { mkdirSync } from 'node:fs';
import { entrar, limpio, observado, paso, sinDesbordeHorizontal } from './lib.mjs';

const PENDIENTE = /llega en una entrega|pantalla pendiente|pr[oó]ximamente|en construcci[oó]n/i;
const TODOS = /^Tod[oa]s\b/;

export const SECCIONES = [
  'Caja',
  'Ventas',
  'Existencias',
  'Compras',
  'Catálogo',
  'Crédito',
  'Clientes',
  'Seguimiento',
  'Reportes',
  'Administración',
  'Taller',
];

const VISTAS = [
  ['escritorio', { width: 1280, height: 720 }],
  ['celular', { width: 390, height: 844 }],
];

async function cargada(p) {
  await p.waitForLoadState('networkidle').catch(() => {});
  await p
    .waitForFunction(() => !document.querySelector('ui-esqueleto'), null, { timeout: 15000 })
    .catch(() => {});
  await p.waitForTimeout(300);
}

/** El área de trabajo de la sección (sin el riel ni la cabecera): ahí viven pestañas, filtros y tablas. */
const TRABAJO = 'main';

/** Pestañas visibles y lo que hay en «Más opciones», sin cambiar de pantalla. */
async function pestanas(p, raiz) {
  const visibles = await p.$$eval(
    `${TRABAJO} a[href^="${raiz}/"]`,
    (as, r) =>
      as
        // Solo las pestañas: un enlace a una ficha (p. ej. una tarjeta del tablero del taller, «/taller/ordenes/…») no lo es.
        .filter(
          (a) =>
            !a.closest('[data-menu-mas]') &&
            a.getBoundingClientRect().width > 0 &&
            !a
              .getAttribute('href')
              .slice(r.length + 1)
              .includes('/'),
        )
        .map((a) => ({
          // Una ficha de reporte lleva su nombre en negritas y debajo «Por periodo» o «Al momento».
          titulo: (a.querySelector('strong') ?? a).textContent.trim(),
          ruta: a.getAttribute('href').slice(r.length + 1),
        })),
    raiz,
  );
  let mas = [];
  const boton = p.locator('[data-mas-opciones]');
  if (await boton.count()) {
    await boton.first().click();
    await p.locator('[data-menu-mas]').waitFor({ timeout: 5000 });
    mas = await p.$$eval(
      '[data-menu-mas] a',
      (as, r) =>
        as.map((a) => {
          // Cada opción del menú se puede pulsar: nada (por ejemplo, el encabezado fijo de una tabla) queda encima.
          const c = a.getBoundingClientRect();
          const dentro =
            c.top >= 0 && c.bottom <= innerHeight && c.left >= 0 && c.right <= innerWidth;
          const arriba = dentro
            ? document.elementFromPoint(c.left + c.width / 2, c.top + c.height / 2)
            : null;
          return {
            titulo: a.textContent.trim(),
            ruta: a.getAttribute('href').slice(r.length + 1),
            tapada: dentro ? !(arriba && (arriba === a || a.contains(arriba))) : null,
          };
        }),
      raiz,
    );
    await p.keyboard.press('Escape');
    await p.waitForTimeout(200);
  }
  return { visibles: dedup(visibles), mas: dedup(mas) };
}

const dedup = (l) => l.filter((x, i) => l.findIndex((y) => y.ruta === x.ruta) === i);

/** Abre una subsección con clics: por su pestaña o, si no está a la vista, desde «Más opciones». */
async function abrir(p, raiz, ruta) {
  const enlace = p.locator(`${TRABAJO} a[href="${raiz}/${ruta}"]:not([data-menu-mas] a)`);
  // Reportes no tiene pestañas: cada reporte se abre desde la lista, a la que se vuelve con «Todos los reportes».
  const aLaLista = p.locator(`${TRABAJO} [data-todos]`);
  if (!(await enlace.count()) && (await aLaLista.count())) {
    await aLaLista.first().click();
    await cargada(p);
  }
  const visible = (await enlace.count()) && (await enlace.first().isVisible());
  if (visible) await enlace.first().click();
  else {
    // El menú puede quedar abierto o cerrarse con el primer clic: se reintenta hasta ver la opción.
    const opcion = p.locator(`[data-menu-mas] a[href="${raiz}/${ruta}"]`);
    for (let i = 0; i < 3 && !(await opcion.isVisible().catch(() => false)); i++) {
      await p.keyboard.press('Escape');
      await p.locator('[data-mas-opciones]').first().click();
      await opcion.waitFor({ timeout: 3000 }).catch(() => {});
    }
    await opcion.click();
  }
  await p.waitForURL((u) => new URL(u).pathname.startsWith(`${raiz}/${ruta}`), { timeout: 10000 });
  await cargada(p);
}

/**
 * Lo que se ve de una pantalla sin tocar nada: título, texto de pendiente, botones con su contenido descentrado, controles de
 * filtro, tablas (encabezado fijo, desplazamiento propio, paginación), campos de fecha e indicadores.
 */
async function mirar(p) {
  return p.evaluate(
    ({ trabajo }) => {
      const main = document.querySelector(trabajo) ?? document.body;
      const visible = (e) => {
        const r = e.getBoundingClientRect();
        const s = getComputedStyle(e);
        return (
          r.width > 1 &&
          r.height > 1 &&
          s.visibility !== 'hidden' &&
          s.display !== 'none' &&
          !e.closest('[aria-hidden=true], [inert]')
        );
      };
      const nombre = (e) =>
        (e.getAttribute('aria-label') || e.textContent || '')
          .replace(/\s+/g, ' ')
          .trim()
          .slice(0, 50);
      const enDialogo = (e) => !!e.closest('[role=dialog], .cdk-overlay-container');

      // Botones con texto cuyo contenido no queda centrado en su caja (tolerancia 2 px en alto y 3 px en ancho).
      const descentrados = [];
      const caja = (b) => {
        const rangos = [];
        const w = document.createTreeWalker(b, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
        for (let n = w.nextNode(); n; n = w.nextNode()) {
          if (n.nodeType === 3) {
            if (!n.textContent.trim()) continue;
            const r = document.createRange();
            r.selectNodeContents(n);
            for (const x of r.getClientRects()) rangos.push(x);
          } else if (['svg', 'img', 'kbd'].includes(n.tagName.toLowerCase()) && visible(n)) {
            rangos.push(n.getBoundingClientRect());
          }
        }
        if (!rangos.length) return null;
        return {
          izq: Math.min(...rangos.map((r) => r.left)),
          der: Math.max(...rangos.map((r) => r.right)),
          arr: Math.min(...rangos.map((r) => r.top)),
          aba: Math.max(...rangos.map((r) => r.bottom)),
        };
      };
      for (const b of main.querySelectorAll('button, a[uiBoton], a.boton, [role=button]')) {
        if (!visible(b) || enDialogo(b)) continue;
        if (b.matches('[role=combobox], [role=tab], [role=menuitem], [role=radio], [role=option]'))
          continue;
        const r = b.getBoundingClientRect();
        const s = getComputedStyle(b);
        const c = caja(b);
        if (!c) continue;
        const pt = parseFloat(s.paddingTop) + parseFloat(s.borderTopWidth);
        const pb = parseFloat(s.paddingBottom) + parseFloat(s.borderBottomWidth);
        const pl = parseFloat(s.paddingLeft) + parseFloat(s.borderLeftWidth);
        const pr = parseFloat(s.paddingRight) + parseFloat(s.borderRightWidth);
        const cyCaja = (r.top + pt + r.bottom - pb) / 2;
        const cyTexto = (c.arr + c.aba) / 2;
        const centrado = /center/.test(s.justifyContent) || s.textAlign === 'center';
        const cxCaja = (r.left + pl + r.right - pr) / 2;
        const cxTexto = (c.izq + c.der) / 2;
        // Un texto que se corta con «…» llena la caja: no se mide de lado.
        const lleno = c.der - c.izq >= r.width - pl - pr - 1;
        const dy = Math.abs(cyCaja - cyTexto);
        const dx = centrado && !lleno ? Math.abs(cxCaja - cxTexto) : 0;
        if (dy > 2 || dx > 3)
          descentrados.push({
            boton: nombre(b),
            dy: Math.round(dy * 10) / 10,
            dx: Math.round(dx * 10) / 10,
            alto: Math.round(r.height),
          });
      }

      // Controles de filtro y botones fuera de las filas: el inventario de lo que la pantalla ofrece.
      const controles = [];
      for (const s of main.querySelectorAll('ui-selector')) {
        if (!visible(s) || enDialogo(s)) continue;
        controles.push(
          'selector:' + (s.querySelector('label')?.textContent ?? '').replace(/\s+/g, ' ').trim(),
        );
      }
      for (const s of main.querySelectorAll('ui-segmentado')) {
        if (!visible(s) || enDialogo(s)) continue;
        controles.push(
          'segmentado:' +
            (s.getAttribute('aria-label') ?? '') +
            ' [' +
            [...s.querySelectorAll('[role=radio]')].map((x) => x.textContent.trim()).join('|') +
            ']',
        );
      }
      for (const s of main.querySelectorAll('ui-busqueda input'))
        if (visible(s) && !enDialogo(s))
          controles.push(
            'busqueda:' + (s.getAttribute('aria-label') || s.getAttribute('placeholder') || ''),
          );
      for (const s of main.querySelectorAll('ui-campo, app-campo-fecha')) {
        if (
          !visible(s) ||
          enDialogo(s) ||
          (s.closest('app-campo-fecha') !== null && s.tagName.toLowerCase() === 'ui-campo')
        )
          continue;
        controles.push(
          (s.tagName.toLowerCase() === 'app-campo-fecha' ? 'fecha:' : 'campo:') +
            (s.querySelector('label')?.textContent ?? '').replace(/\s+/g, ' ').trim(),
        );
      }
      for (const s of main.querySelectorAll('input[type=checkbox]')) {
        if (!visible(s) || enDialogo(s) || s.closest('[role=row]')) continue;
        const l = s.closest('label')?.textContent ?? s.getAttribute('aria-label') ?? '';
        controles.push('casilla:' + l.replace(/\s+/g, ' ').trim());
      }
      // Los botones de las filas, por su texto (los mismos datos dan las mismas acciones).
      for (const b of main.querySelectorAll('[role=row] button, tbody button')) {
        if (!visible(b) || enDialogo(b)) continue;
        const t = (b.textContent || '').replace(/\s+/g, ' ').trim();
        if (t) controles.push('fila:' + t);
      }
      for (const b of main.querySelectorAll('button')) {
        if (
          !visible(b) ||
          enDialogo(b) ||
          b.closest('[role=row], ui-selector, ui-segmentado, app-pie-paginacion, [data-menu-mas]')
        )
          continue;
        if (b.matches('[data-mas-opciones], [data-calendario]')) continue;
        const t = nombre(b)
          .replace(/\s*(Alt|Ctrl|F\d+)\b.*$/, '')
          .trim();
        if (t) controles.push('boton:' + t);
      }

      // Tablas: encabezado fijo, desplazamiento propio, filas y paginación compacta.
      const tablas = [...main.querySelectorAll('ui-tabla, app-tabla-reporte')]
        .filter((t) => visible(t) && !enDialogo(t))
        .map((t) => {
          // En la tabla de reportes lo fijo son las celdas del encabezado (la fila no se mueve sola).
          const enc = t.matches('app-tabla-reporte')
            ? t.querySelector('thead th')
            : t.querySelector('.envoltura-encabezado, [role=row].encabezado, thead');
          const cont = t.querySelector('.contenedor, .visor');
          // El pie de paginación de esta tabla: el primero que sigue a la tabla dentro de la pantalla.
          const pie = [...main.querySelectorAll('app-pie-paginacion')].find(
            (x) => t.compareDocumentPosition(x) & Node.DOCUMENT_POSITION_FOLLOWING,
          );
          const botonesPie = pie
            ? ['primero', 'anterior', 'siguiente', 'ultimo'].filter((k) =>
                pie.querySelector(`[data-${k}]`),
              )
            : [];
          const altos = pie
            ? [...pie.querySelectorAll('button')].map((b) =>
                Math.round(b.getBoundingClientRect().height),
              )
            : [];
          return {
            etiqueta:
              t.getAttribute('etiqueta') ||
              t.querySelector('[role=grid], table')?.getAttribute('aria-label') ||
              '',
            filas: t.querySelectorAll('[role=row]:not(.encabezado), tbody tr').length,
            encabezadoFijo: (() => {
              if (!enc) return null;
              // Se desplaza lo que desplaza a la tabla (su propio contenedor o la página) y se ve si el encabezado se queda.
              let caja = null;
              for (let a = enc.parentElement; a; a = a.parentElement) {
                const o = getComputedStyle(a).overflowY;
                if ((o === 'auto' || o === 'scroll') && a.scrollHeight > a.clientHeight + 4) {
                  caja = a;
                  break;
                }
                if (a === document.documentElement) break;
              }
              const pagina = !caja;
              const el = caja ?? document.scrollingElement;
              const filas = t.querySelectorAll('[role=row]:not(.encabezado), tbody tr');
              if (filas.length < 2 || el.scrollHeight <= el.clientHeight + 4)
                return 'sin-desplazamiento';
              const antes = el.scrollTop;
              const tope = pagina ? 0 : caja.getBoundingClientRect().top;
              // Se desplaza hasta que el inicio de la tabla pase 60 px por encima de su área.
              const hace = enc.getBoundingClientRect().top - tope + 60;
              const maximo = el.scrollHeight - el.clientHeight - antes;
              if (maximo < hace) return 'sin-desplazamiento';
              el.scrollTop = antes + hace;
              const top = enc.getBoundingClientRect().top;
              el.scrollTop = antes;
              // Fijo: el encabezado se queda pegado arriba de su área en lugar de irse con las filas.
              return top >= tope - 2;
            })(),
            posicionEncabezado: enc ? getComputedStyle(enc).position : null,
            desplazamientoPropio: cont
              ? ['auto', 'scroll'].includes(getComputedStyle(cont).overflowY) ||
                ['auto', 'scroll'].includes(getComputedStyle(cont).overflowX)
              : false,
            pie: botonesPie,
            altoBotonesPie: altos.length ? Math.max(...altos) : null,
            altoBotonesFila: Math.max(
              0,
              ...[...t.querySelectorAll('[role=row] button, tbody button')]
                .filter(visible)
                .map((b) => Math.round(b.getBoundingClientRect().height)),
            ),
            // D11 (IT-871): encabezados e importes que se cortan (más contenido que el ancho o el alto de su celda).
            ...(t.matches('ui-tabla')
              ? {
                  encabezadosCortados: [...t.querySelectorAll('[role=columnheader]')]
                    .filter(
                      (c) =>
                        visible(c) &&
                        (c.scrollWidth > c.clientWidth + 1 || c.scrollHeight > c.clientHeight + 1),
                    )
                    .map((c) => (c.textContent ?? '').replace(/\s+/g, ' ').trim())
                    .filter(Boolean),
                  // Las celdas con plantilla propia (una cifra con su insignia) las dimensiona su pantalla: van aparte.
                  celdasConPlantillaCortadas: [
                    ...new Set(
                      [...t.querySelectorAll('[role=gridcell][data-tipo=cifra][data-plantilla]')]
                        .filter((c) => visible(c) && c.scrollWidth > c.clientWidth + 1)
                        .map((c) => (c.textContent ?? '').replace(/\s+/g, ' ').trim())
                        .filter(Boolean),
                    ),
                  ].slice(0, 5),
                  celdasCortadas: [
                    ...new Set(
                      [
                        ...t.querySelectorAll(
                          '[role=gridcell][data-tipo=cifra]:not([data-plantilla])',
                        ),
                      ]
                        .filter((c) => visible(c) && c.scrollWidth > c.clientWidth + 1)
                        .map((c) => (c.textContent ?? '').replace(/\s+/g, ' ').trim())
                        .filter(Boolean),
                    ),
                  ].slice(0, 5),
                }
              : {}),
          };
        });

      const fechas = [...main.querySelectorAll('app-campo-fecha')]
        .filter((f) => visible(f) && !enDialogo(f))
        .map((f) => ({
          etiqueta: (f.querySelector('label')?.textContent ?? '').replace(/\s+/g, ' ').trim(),
          calendario: !!f.querySelector('input[type=date][data-calendario]'),
        }));
      // Una fecha que todavía se escribe sin calendario (texto «AAAA-MM-DD» en un ui-campo suelto).
      const fechasSinCalendario = [...main.querySelectorAll('ui-campo')]
        .filter(
          (c) =>
            visible(c) &&
            !enDialogo(c) &&
            !c.closest('app-campo-fecha') &&
            /AAAA-MM-DD|fecha/i.test(
              (c.querySelector('label')?.textContent ?? '') +
                (c.querySelector('input')?.getAttribute('placeholder') ?? ''),
            ),
        )
        .map((c) => (c.querySelector('label')?.textContent ?? '').replace(/\s+/g, ' ').trim());

      const indicadores = [...main.querySelectorAll('[data-indicador]')]
        .filter(visible)
        .map((k) => {
          const r = k.getBoundingClientRect();
          return {
            id: k.getAttribute('data-indicador'),
            texto: k.innerText.replace(/\s+/g, ' ').trim().slice(0, 80),
            cortado:
              k.scrollWidth > k.clientWidth + 1 ||
              [...k.querySelectorAll('*')].some(
                (x) => x.getBoundingClientRect().right > r.right + 1,
              ),
          };
        });

      const cuerpo = main.innerText.replace(/\s+/g, ' ').trim();
      return {
        titulo: (main.querySelector('h2, h1')?.textContent ?? '').trim(),
        caracteres: cuerpo.length,
        textoInicio: cuerpo.slice(0, 160),
        descentrados,
        controles: [...new Set(controles)],
        tablas,
        fechas,
        fechasSinCalendario,
        indicadores,
        ver50: !!main.querySelector('[data-ver-50]'),
      };
    },
    { trabajo: TRABAJO },
  );
}

const filasVisibles = (p) =>
  p.evaluate(() => {
    const t = [...document.querySelectorAll('main ui-tabla, main app-tabla-reporte')].find(
      (x) => x.getBoundingClientRect().height > 1,
    );
    return t ? t.querySelectorAll('[role=row]:not(.encabezado), tbody tr').length : -1;
  });

/**
 * IT-874: lee las filas hasta que la cuenta se repita en lecturas seguidas (la tabla terminó de pintar lo que trajo el
 * filtro), con un tope de tiempo. Si no se estabiliza, avisa en la bitácora del recorrido y da la última lectura: la
 * comprobación que la usa decide igual que antes, sin tolerancia de más.
 */
async function filasEstables(p, { lecturas = 3, pausa = 200, tope = 6000 } = {}) {
  const inicio = Date.now();
  let ultima = await filasVisibles(p);
  let iguales = 1;
  while (iguales < lecturas) {
    if (Date.now() - inicio > tope) {
      console.warn(
        `  la tabla no dejó de cambiar en ${tope / 1000} s (última lectura: ${ultima} filas)`,
      );
      return ultima;
    }
    await p.waitForTimeout(pausa);
    const ahora = await filasVisibles(p);
    iguales = ahora === ultima ? iguales + 1 : 1;
    ultima = ahora;
  }
  return ultima;
}

/** Espera a que termine lo que pidió un filtro (red quieta) y a que la tabla deje de cargar. */
async function asentar(p) {
  await p.waitForTimeout(250);
  await p.waitForLoadState('networkidle').catch(() => {});
  await p.waitForTimeout(250);
}

/** Pantallas que piden los datos con «Consultar» (Reportes): después de elegir se consulta, como lo haría la persona. */
async function consultarSiHayBoton(p) {
  const b = p.locator(`${TRABAJO} [data-consultar]`);
  if ((await b.count()) && (await b.first().isEnabled())) {
    await b.first().click();
    await asentar(p);
  }
}

/** Cada combo de filtro: sus opciones; los de estado deben poder volver a «Todos»; elegir otra y volver deja la lista igual. */
async function probarSelectores(p, consultas) {
  const salida = [];
  const n = await p.locator(`${TRABAJO} ui-selector`).count();
  for (let i = 0; i < n; i++) {
    const s = p.locator(`${TRABAJO} ui-selector`).nth(i);
    if (!(await s.isVisible())) continue;
    if (await s.evaluate((e) => !!e.closest('[role=dialog]'))) continue;
    const etiqueta = limpio(
      await s
        .locator('label')
        .first()
        .innerText()
        .catch(() => ''),
    );
    const combo = s.locator('[role=combobox]').first();
    if (!(await combo.count()) || (await combo.isDisabled().catch(() => true))) continue;
    const inicial = await filasVisibles(p);
    const elegidoAntes = limpio(await combo.innerText().catch(() => ''));
    await combo.scrollIntoViewIfNeeded();
    await combo.click();
    const opciones = p.locator('.ui-selector-opcion');
    await opciones
      .first()
      .waitFor({ timeout: 4000 })
      .catch(() => {});
    const textos = (await opciones.allInnerTexts()).map(limpio);
    const r = {
      etiqueta,
      opciones: textos.slice(0, 12),
      total: textos.length,
      todos: textos.some((t) => TODOS.test(t)),
      inicial,
      elegidoAntes,
    };
    if (textos.length < 2) {
      await p.keyboard.press('Escape');
      salida.push(r);
      continue;
    }
    const otra = textos.findIndex((t, k) => k > 0 && t !== elegidoAntes && !TODOS.test(t));
    const antes = consultas.length;
    await opciones.nth(otra < 0 ? 1 : otra).click();
    await asentar(p);
    await consultarSiHayBoton(p);
    r.consultoAlElegir = consultas.length > antes;
    r.conOtra = await filasVisibles(p);
    const elegir = async (texto) => {
      await combo.click();
      await opciones
        .first()
        .waitFor({ timeout: 4000 })
        .catch(() => {});
      const o = p.locator('.ui-selector-opcion').filter({ hasText: texto });
      const exacta = (await o.allInnerTexts()).map(limpio).findIndex((t) => t === texto);
      if (exacta < 0) {
        await p.keyboard.press('Escape');
        return false;
      }
      const antes2 = consultas.length;
      await o.nth(exacta).click();
      await asentar(p);
      await consultarSiHayBoton(p);
      return {
        consulto: consultas.length > antes2,
        filas: await filasEstables(p),
        mostrado: limpio(await combo.innerText().catch(() => '')),
      };
    };
    // «Todos» (cuando lo hay) quita el filtro; después se vuelve a la opción de partida.
    const todos = textos.find((t) => TODOS.test(t));
    if (todos) r.conTodos = await elegir(todos);
    r.regresoA = elegidoAntes;
    const vuelta = await elegir(elegidoAntes);
    r.final = vuelta ? vuelta.filas : null;
    salida.push(r);
  }
  return salida;
}

/** Cada segmentado: cada opción se puede elegir y al volver a la primera la lista queda como estaba. */
async function probarSegmentados(p, consultas) {
  const salida = [];
  const grupos = p.locator(`${TRABAJO} ui-segmentado`);
  const n = await grupos.count();
  for (let i = 0; i < n; i++) {
    const g = grupos.nth(i);
    if (!(await g.isVisible())) continue;
    const radios = g.locator('[role=radio]');
    const k = await radios.count();
    if (k < 2) continue;
    const inicialIdx = await radios.evaluateAll((rs) =>
      rs.findIndex((r) => r.getAttribute('aria-checked') === 'true'),
    );
    const inicial = await filasVisibles(p);
    const r = {
      etiqueta: await g.getAttribute('aria-label').catch(() => ''),
      opciones: [],
      inicial,
    };
    for (let j = 0; j < k; j++) {
      if (j === inicialIdx) continue;
      const antes = consultas.length;
      await radios.nth(j).scrollIntoViewIfNeeded();
      await radios.nth(j).click();
      await asentar(p);
      r.opciones.push({
        opcion: limpio(await radios.nth(j).innerText()),
        marcada: (await radios.nth(j).getAttribute('aria-checked')) === 'true',
        consulto: consultas.length > antes,
        filas: await filasVisibles(p),
      });
    }
    if (inicialIdx >= 0) {
      await radios.nth(inicialIdx).click();
      await asentar(p);
    }
    r.final = await filasVisibles(p);
    salida.push(r);
  }
  return salida;
}

/** Cada campo de fecha: se escribe, rechaza una fecha imposible y se elige en el calendario. */
async function probarFechas(p) {
  const salida = [];
  const campos = p.locator(`${TRABAJO} app-campo-fecha`);
  const n = await campos.count();
  for (let i = 0; i < n; i++) {
    const c = campos.nth(i);
    if (!(await c.isVisible())) continue;
    // Solo filtros: un campo de fecha dentro de un formulario no se prueba con Enter (podría enviarlo).
    if (await c.evaluate((e) => !!e.closest('[role=dialog], form'))) continue;
    const texto = c.locator('input:not([data-calendario])').first();
    const etiqueta = limpio(
      await c
        .locator('label')
        .first()
        .innerText()
        .catch(() => ''),
    );
    const previo = await texto.inputValue();
    await texto.fill('2026-02-31');
    await texto.press('Enter');
    await asentar(p);
    let error = limpio(
      await c
        .locator('[id^="ui-campo-error"], [role=alert]')
        .allInnerTexts()
        .then((x) => x.join(' '))
        .catch(() => ''),
    );
    // Algunas pantallas validan al aplicar el periodo.
    if (!error) {
      const aplicar = p.locator(`${TRABAJO} button`, {
        hasText: /^(Aplicar|Consultar|Buscar|Filtrar)$/,
      });
      if (await aplicar.count()) {
        await aplicar.first().click();
        await asentar(p);
        error = limpio(
          await c
            .locator('[id^="ui-campo-error"], [role=alert]')
            .allInnerTexts()
            .then((x) => x.join(' '))
            .catch(() => ''),
        );
      }
    }
    // El calendario deja una fecha real escrita en el campo.
    await c.locator('input[data-calendario]').evaluate((e) => {
      e.value = '2026-12-01';
      e.dispatchEvent(new Event('change', { bubbles: true }));
    });
    await asentar(p);
    const tras = await texto.inputValue();
    await texto.fill(previo);
    await texto.press('Enter');
    await asentar(p);
    salida.push({ etiqueta, errorConImposible: error, calendarioEscribe: tras === '2026-12-01' });
  }
  return salida;
}

/** La búsqueda de la pantalla: algo que no existe deja la lista vacía con aviso, y al borrar vuelve lo de antes. */
async function probarBusqueda(p) {
  // La búsqueda de la lista, no la de un selector de producto o proveedor.
  const caja = p
    .locator(
      `${TRABAJO} ui-busqueda:not(app-selector-concepto ui-busqueda):not(app-selector-tercero ui-busqueda):not(app-selector-de-parte ui-busqueda) input`,
    )
    .first();
  if (!(await caja.count()) || !(await caja.isVisible())) return null;
  const inicial = await filasVisibles(p);
  await caja.fill('zzqqxx');
  await caja.press('Enter');
  await asentar(p);
  const sinResultado = await filasVisibles(p);
  const aviso = limpio(
    await p
      .locator(`${TRABAJO} ui-estado-vacio`)
      .allInnerTexts()
      .then((x) => x.join(' '))
      .catch(() => ''),
  );
  await caja.fill('');
  await caja.press('Enter');
  await asentar(p);
  return { inicial, sinResultado, aviso, final: await filasVisibles(p) };
}

/** «Ver 50 filas»: encendido, la lista pide 50 por página. */
async function probarVer50(p, consultas) {
  const casilla = p.locator(`${TRABAJO} [data-ver-50]`).first();
  if (!(await casilla.count()) || !(await casilla.isVisible())) return null;
  // Una lista que espera un criterio (cliente, producto) no consulta al cambiar el interruptor: no hay nada que medir, y
  // una consulta ajena que caiga en la ventana (un aviso, un combo) no debe leerse como «no pidió 50».
  if (
    await p
      .locator(`${TRABAJO} [data-falta-filtro]`)
      .first()
      .isVisible()
      .catch(() => false)
  )
    return null;
  const antes = consultas.length;
  const estaba = await casilla.isChecked();
  if (estaba) {
    await casilla.uncheck();
    await asentar(p);
  }
  await casilla.check();
  await asentar(p);
  // La consulta de 50 puede salir un poco después de asentar (la lista aún releía tras el filtro anterior): hasta 3 s.
  for (let i = 0; i < 12 && !consultas.slice(antes).some((u) => /[?&]tamano=50\b/.test(u)); i++)
    await p.waitForTimeout(250);
  const nuevas = consultas.slice(antes);
  return {
    pide50: nuevas.some((u) => /[?&]tamano=50\b/.test(u)),
    consultas: nuevas.length,
    urls: nuevas.slice(0, 4).map((u) => u.replace(/^.*\/api\/v1/, '')),
    filas: await filasVisibles(p),
  };
}

export async function recorrer({ navegador, siembra }) {
  const res = (observado.datos.rediseno = {});
  for (const [vista, tam] of VISTAS) {
    const { p, ctx } = await entrar(navegador, `rediseno-${vista}`, siembra.persona);
    await p.setViewportSize(tam);
    const consultas = [];
    p.on('request', (q) => {
      if (q.method() === 'GET' && /\/api\/v1\//.test(q.url())) consultas.push(q.url());
    });
    res[vista] = {};
    // `secciones` en la siembra recorre solo esas (para iterar rápido); sin ella, todas.
    for (const seccion of siembra.secciones ?? SECCIONES) {
      await paso(`rediseño ${vista}: ${seccion}`, async () => {
        // «Seguimiento» lleva el número de pendientes junto al nombre: se busca por el inicio del nombre.
        await p
          .getByRole('link', { name: new RegExp(`^${seccion}(,|\\s|$)`) })
          .first()
          .click();
        await cargada(p);
        const raiz = new URL(p.url()).pathname.split('/').slice(0, 2).join('/');
        const tabs = await pestanas(p, raiz);
        // Una sección detrás de una bandera apagada (Taller) es la pantalla pendiente, sin pestañas: se anota y se sigue.
        if (tabs.visibles.length === 0 && tabs.mas.length === 0) {
          const texto = await p
            .locator(TRABAJO)
            .innerText()
            .catch(() => '');
          if (PENDIENTE.test(texto)) {
            res[vista][seccion] = { raiz, ausente: true };
            return;
          }
        }
        const s = (res[vista][seccion] = { raiz, ...tabs, pantallas: {} });
        for (const sub of [...tabs.visibles, ...tabs.mas]) {
          const donde = `${vista} ${seccion} > ${sub.titulo}`;
          try {
            await abrir(p, raiz, sub.ruta);
            const vista0 = await mirar(p);
            await sinDesbordeHorizontal(p, donde);
            const x = { ...vista0, pendiente: PENDIENTE.test(vista0.textoInicio) };
            // Las interacciones con filtros, en computadora (en celular solo se revisa cómo se ve).
            if (vista === 'escritorio') {
              x.busqueda = await probarBusqueda(p);
              x.selectores = await probarSelectores(p, consultas);
              x.segmentados = await probarSegmentados(p, consultas);
              x.fechasProbadas = await probarFechas(p);
              x.ver50 = await probarVer50(p, consultas);
            }
            mkdirSync(`/fotos/rediseno/${vista}`, { recursive: true });
            await p.screenshot({ path: `/fotos/rediseno/${vista}/${seccion}-${sub.ruta}.png` });
            s.pantallas[sub.ruta] = { ...x, encabezadoDePantalla: x.titulo, titulo: sub.titulo };
          } catch (e) {
            s.pantallas[sub.ruta] = {
              titulo: sub.titulo,
              error: String(e?.message ?? e).slice(0, 300),
            };
            await p.keyboard.press('Escape').catch(() => {});
          }
        }
      });
    }
    await ctx.close();
  }
}
