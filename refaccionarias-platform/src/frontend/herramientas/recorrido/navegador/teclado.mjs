// Guion «solo con teclado» (IT-305; CP-POS-55). Una venta de contado de tres líneas, desde el inicio de sesión hasta el comprobante
// registrado y la venta nueva, SIN un solo clic: todo es `keyboard.press`/`keyboard.type`. La página cuenta los eventos de ratón
// (`mousedown`, `pointerdown`) y deben ser cero. Si una tecla falta, el paso falla y se dice dónde quedó el foco.
import { mkdirSync, writeFileSync } from 'node:fs';
import { base, foto, limpio, observado, paso, registrar } from './lib.mjs';

const foco = (p) =>
  p.evaluate(() => {
    const e = document.activeElement;
    return `${e?.tagName?.toLowerCase()} «${(e?.getAttribute('aria-label') || e?.textContent || e?.getAttribute('placeholder') || '').trim().slice(0, 60)}»`;
  });

/** Tabula hasta que el elemento enfocado sea el enlace con ese texto. `false`: no se alcanza con Tab. */
async function tabHastaEnlace(p, nombre, maximo = 80) {
  for (let i = 0; i < maximo; i++) {
    await p.keyboard.press('Tab');
    const es = await p.evaluate(
      (n) =>
        document.activeElement?.tagName === 'A' && document.activeElement.textContent.trim() === n,
      nombre,
    );
    if (es) return true;
  }
  return false;
}

/** Foco en body tras el cierre del cobro: deja captura, texto y un resumen corto en el log (IT-772). */
async function guardarEvidenciaDelFoco(p, F) {
  const e = await p.evaluate(() => ({
    activo: (document.activeElement?.outerHTML ?? '').slice(0, 500),
    href: location.href,
    focos: window.__focoLog ?? [],
    dom: window.__domLog ?? [],
    ahora: Math.round(performance.now()),
    dialogo: !!document.querySelector('app-cobro-dialogo'),
    pendientes: !!document.querySelector('app-pendientes'),
  }));
  // Diagnóstico ampliado: el filtro y los primeros 5 botones, y si el filtro acepta el foco.
  e.controles = await p.evaluate(() => {
    const ficha = (el) => {
      if (!el) return null;
      const cs = getComputedStyle(el);
      let oculto = null;
      for (let a = el; a; a = a.parentElement)
        if (a.hasAttribute('inert') || a.getAttribute('aria-hidden') === 'true') {
          oculto =
            a.tagName.toLowerCase() + (a.hasAttribute('inert') ? '[inert]' : '[aria-hidden]');
          break;
        }
      return {
        html: el.outerHTML.slice(0, 200),
        disabled: el.disabled ?? null,
        tabIndex: el.tabIndex,
        display: cs.display,
        visibility: cs.visibility,
        ancestroInertOOculto: oculto,
      };
    };
    const filtro =
      document.querySelector('input[aria-label="Folio o cliente"]') ??
      [...document.querySelectorAll('label')].find((l) => l.textContent.includes('Folio o cliente'))
        ?.control ??
      null;
    const antes = document.activeElement?.tagName;
    filtro?.focus();
    return {
      filtro: ficha(filtro),
      focoAlFiltro: {
        existe: !!filtro,
        antes,
        despues: document.activeElement?.tagName,
        esElFiltro: document.activeElement === filtro,
      },
      botones: [...document.querySelectorAll('button')].slice(0, 5).map(ficha),
    };
  });
  try {
    mkdirSync('/fotos', { recursive: true });
    await p.screenshot({ path: '/fotos/fallo-foco.png' });
    writeFileSync('/fotos/fallo-foco.txt', JSON.stringify({ ...F, ...e }, null, 1));
  } catch (err) {
    console.log('fallo-foco: no se pudo guardar', String(err).slice(0, 120));
  }
  const l = (x) => JSON.stringify(x).slice(0, 220);
  console.log(
    [
      'fallo-foco: ' + F.foco + ' en ' + e.href,
      'activo: ' + e.activo.slice(0, 160),
      `DOM al final: dialogo=${e.dialogo} pendientes=${e.pendientes} (t=${e.ahora})`,
      'filtro.focus(): ' + l(e.controles.focoAlFiltro),
      ...e.dom.slice(-3).map((d) => 'dom ' + l(d)),
      ...e.focos.slice(-4).map((d) => 'foco ' + l(d)),
    ]
      .slice(0, 10)
      .join('\n'),
  );
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {});
  const ctx = await navegador.newContext({
    viewport: { width: 1280, height: 720 },
    locale: 'es-MX',
  });
  await ctx.addInitScript(() => {
    window.__raton = 0;
    for (const t of ['mousedown', 'pointerdown'])
      window.addEventListener(t, () => window.__raton++, true);
  });
  const p = await ctx.newPage();
  registrar('cajero-teclado', p);
  p.on('console', (m) => {
    if (m.type() === 'error' && !/\b404 \(Not Found\)/.test(m.text()))
      observado.consola.push({ quien: 'cajero-teclado', texto: m.text().slice(0, 300) });
  });
  p.on('response', (r) => {
    if (r.status() >= 500) observado.http5xx.push({ estado: r.status(), url: r.url() });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(r.url()))
      observado.respuestas404.push({ url: r.url().replace(base, '') });
  });

  await paso('A. Entrar solo con el teclado', async () => {
    await p.goto(base + '/');
    const usuario = p.getByLabel('Usuario');
    await usuario.waitFor();
    for (let i = 0; i < 10; i++) {
      if (await usuario.evaluate((e) => e === document.activeElement)) break;
      await p.keyboard.press('Tab');
    }
    await p.keyboard.type(s.cajeroTeclado.acceso);
    await p.keyboard.press('Tab');
    await p.keyboard.type(s.cajeroTeclado.contrasena);
    await p.keyboard.press('Enter');
    await p.locator('app-tablero-de-inicio h1').waitFor(); // Inicio del diseño 2026-12
  });

  await paso('B. Ir a «Venta» con Tab y Enter', async () => {
    R.llegoAVenta = await tabHastaEnlace(p, 'Venta');
    if (!R.llegoAVenta)
      throw new Error('Con Tab no se llega al enlace «Venta»: ' + (await foco(p)));
    await p.keyboard.press('Enter');
    await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
    // Al entrar, lo que lea el escáner ya tiene a dónde llegar (diseño §7).
    await p.waitForFunction(() =>
      document.activeElement?.getAttribute('placeholder')?.startsWith('Código de barras'),
    );
  });

  await paso('C. Tres líneas como las lee el escáner: código y Enter', async () => {
    let n = 0;
    for (const x of s.productosTeclado) {
      await p.keyboard.type(x.codigo, { delay: 10 });
      await p.keyboard.press('Enter');
      n++;
      await p.waitForFunction((k) => document.querySelectorAll('[data-linea]').length === k, n);
    }
    await p.waitForFunction(
      (t) => document.querySelector('[data-total-venta]')?.textContent.includes(t),
      '$' + s.totalTeclado,
    );
    R.lineas = await p.locator('[data-linea]').count();
    R.total = limpio(await p.locator('[data-total-venta]').innerText());
    await foto(p, 'T1-tres-lineas');
  });

  await paso('D. F9, importe recibido y Enter', async () => {
    await p.keyboard.press('F9');
    await p.waitForFunction(() => document.activeElement?.closest('[data-forma="efectivo"]'));
    // El campo llega con lo que falta ya seleccionado: escribir encima lo cambia.
    await p.keyboard.type(s.recibidoTeclado);
    await p.locator('[data-cambio]').waitFor();
    await foto(p, 'T2-cobro');
    await p.keyboard.press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    R.cambio = limpio(await p.locator('[data-cambio-registrado]').innerText());
    await foto(p, 'T3-registrado');
  });

  await paso('E. «Venta nueva» con Enter y el foco de vuelta en la búsqueda', async () => {
    await p.waitForFunction(() => document.activeElement?.hasAttribute('data-nueva-venta'));
    await p.keyboard.press('Enter');
    await p.locator('.cobro').waitFor({ state: 'detached' });
    await p.locator('[data-ticket-vacio]').waitFor();
    R.ticketVacio = true;
    R.focoEnBusqueda = await p
      .waitForFunction(
        () => document.activeElement?.getAttribute('placeholder')?.startsWith('Código de barras'),
        null,
        { timeout: 5000 },
      )
      .then(
        () => true,
        () => false,
      );
    R.foco = await foco(p);
    await foto(p, 'T4-venta-nueva');
  });

  await paso('F. Cobrar en caja un documento pendiente, solo con el teclado', async () => {
    const D = s.pendienteTeclado;
    const F = (R.pendiente = {});
    F.llego = await tabHastaEnlace(p, 'Caja');
    if (!F.llego) throw new Error('Con Tab no se llega al enlace «Caja»: ' + (await foco(p)));
    await p.keyboard.press('Enter');
    // La sección se carga al entrar: se espera a que sus pestañas existan antes de recorrerlas con Tab.
    await p.getByRole('link', { name: 'Pendientes de cobro', exact: true }).first().waitFor();
    if (!(await tabHastaEnlace(p, 'Pendientes de cobro')))
      throw new Error('Con Tab no se llega a «Pendientes de cobro»: ' + (await foco(p)));
    await p.keyboard.press('Enter');
    await p.getByRole('heading', { name: 'Pendientes de cobro' }).waitFor();
    await p.getByText(D.folio).first().waitFor();
    // «Marcar» el documento: el botón «Cobrar» de su fila, alcanzado con Tab.
    F.llegoACobrar = false;
    for (let i = 0; i < 80 && !F.llegoACobrar; i++) {
      await p.keyboard.press('Tab');
      F.llegoACobrar = await p.evaluate(
        (n) => document.activeElement?.getAttribute('aria-label') === n,
        `Cobrar ${D.folio}`,
      );
    }
    if (!F.llegoACobrar)
      throw new Error(`Con Tab no se llega a «Cobrar ${D.folio}»: ` + (await foco(p)));
    await p.keyboard.press('Enter');
    await p.waitForFunction(() => document.activeElement?.closest('[data-forma="efectivo"]'));
    F.total = limpio(await p.locator('app-cobro-dialogo [data-total] strong').innerText());
    await p.keyboard.type(D.recibido);
    await p.locator('app-cobro-dialogo [data-cambio]').waitFor();
    await foto(p, 'T5-cobro-pendiente');
    await p.keyboard.press('Enter');
    await p.locator('app-cobro-dialogo [data-registrado]').waitFor();
    F.cambio = limpio(await p.locator('app-cobro-dialogo [data-cambio-registrado]').innerText());
    await foto(p, 'T6-pendiente-registrado');
    await p.waitForFunction(() => document.activeElement?.hasAttribute('data-nueva-venta'));
    // Evidencia del foco tras el cierre (IT-772): foco y DOM con su hora, para explicar un «body».
    await p.evaluate(() => {
      const w = window;
      w.__focoLog = [];
      w.__domLog = [];
      const corto = (e) =>
        e
          ? `${e.tagName?.toLowerCase()}${e.id ? '#' + e.id : ''}[${(e.getAttribute?.('aria-label') || e.textContent || '').trim().slice(0, 30)}]`
          : null;
      for (const t of ['focusin', 'focusout'])
        document.addEventListener(
          t,
          (ev) => {
            if (w.__focoLog.length < 50)
              w.__focoLog.push({
                t: Math.round(performance.now()),
                tipo: t,
                destino: corto(ev.target),
                relacionado: corto(ev.relatedTarget),
              });
          },
          true,
        );
      const marcas = ['app-cobro-dialogo', 'app-pendientes'];
      new MutationObserver((ms) => {
        for (const m of ms)
          for (const [lista, accion] of [
            [m.addedNodes, 'puesto'],
            [m.removedNodes, 'quitado'],
          ])
            for (const n of lista)
              for (const q of marcas)
                if (
                  n.nodeType === 1 &&
                  (n.matches?.(q) || n.querySelector?.(q)) &&
                  w.__domLog.length < 50
                )
                  w.__domLog.push({ t: Math.round(performance.now()), marca: q, accion });
      }).observe(document.body, { childList: true, subtree: true });
    });
    await p.keyboard.press('Enter');
    await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
    // El foco vuelve en dos pasadas (0 y 400 ms): se sondea hasta 1500 ms antes de afirmar.
    F.focoUtil = false;
    for (let t = 0; t < 1500 && !F.focoUtil; t += 100) {
      F.focoUtil = await p.evaluate(() => {
        const e = document.activeElement;
        return !!e && e !== document.body && e.tagName !== 'HTML';
      });
      if (!F.focoUtil) await p.waitForTimeout(100);
    }
    F.foco = await foco(p);
    if (!F.focoUtil) await guardarEvidenciaDelFoco(p, F);
    R.eventosDeRaton = await p.evaluate(() => window.__raton);
  });
}
