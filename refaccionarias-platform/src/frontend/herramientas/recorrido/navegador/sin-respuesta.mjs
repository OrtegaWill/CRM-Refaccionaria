// Guion «sin respuesta» (IT-305; DEC-214: opción B1 y condiciones C1 a C4). Cobro de un abono y reversa de un abono cuya respuesta
// se pierde: la red se corta en el navegador (`route`), antes o después de que el servidor reciba el envío. Cada comprobación se
// anota en `datos.casos`; las peticiones SIN cuerpo a `/pos/cobros` o `/pos/reembolsos` son las sondas y se registran todas.
import { autorizarAqui, base, entrar, foto, irA, limpio, observado, paso, ver50 } from './lib.mjs';

const COBROS = '/pos/cobros';
const REEMBOLSOS = '/pos/reembolsos';
const DIARIO = 'pos.diario-de-cobros';

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { casos: [], raros: [] });
  const caso = (nombre, ok, detalle = '') => {
    R.casos.push({ nombre, ok: Boolean(ok), detalle: String(detalle).slice(0, 400) });
    console.log(ok ? '   ok ' : '   FALLA', nombre, ok ? '' : String(detalle).slice(0, 300));
  };
  // La caída de red, el 400 de la sonda y el 403 simulado salen en la consola: se provocan a propósito.
  observado.redCortadaAposta = true;
  observado.esperadoConsola = /\b400 \(Bad Request\)|\b403 \(Forbidden\)|ERR_CONNECTION_RESET/;

  const sondas = [];
  let simular403 = false;
  /** Lo que se vigila en cada contexto: sondas (POST sin cuerpo) y 4xx que no sean parte del guion. */
  const vigilar = (ctx) =>
    ctx.on('response', (r) => {
      const q = r.request();
      const u = r.url().replace(base, '');
      const dinero = q.method() === 'POST' && /\/pos\/(cobros|reembolsos)$/.test(u);
      const sonda = dinero && !q.postData();
      if (sonda)
        sondas.push({
          ruta: u.replace('/api/v1', ''),
          clave: q.headers()['idempotency-key'],
          estado: r.status(),
        });
      const e = r.status();
      const esperado =
        e < 400 ||
        (e === 404 && /\/pos\/(pagos\/[^/]+|turnos\/actual)$/.test(u)) ||
        (sonda && (e === 400 || (e === 403 && simular403))) ||
        (dinero && e === 428);
      if (!esperado) R.raros.push(`${q.method()} ${e} ${u}`);
    });

  const cajero = await entrar(navegador, 'cajero-sr', s.cajeroSr);
  const ctx = cajero.ctx;
  let p = cajero.p;
  vigilar(ctx);
  p.on('dialog', (d) => d.accept()); // «¿recargar y perder la captura?»: sí, es lo que se prueba

  /**
   * Pierde la respuesta del PRÓXIMO envío con cuerpo a esa ruta. `llega`: el servidor lo recibe y registra (la respuesta se
   * pierde); si no, nunca le llega. `colgado`: no se corta, se deja sin contestar (vence el plazo de 30 s). `saltar`: envíos
   * que pasan antes (el primero de la reversa, que responde 428). Un 428 siempre pasa. Las sondas nunca se tocan.
   */
  async function perder(ruta, { llega = false, colgado = false, saltar = 0 } = {}) {
    const patron = `**/api/v1${ruta}`;
    const x = { clave: null, estadoReal: null };
    let pendiente = null;
    await ctx.route(patron, async (route) => {
      const q = route.request();
      if (q.method() !== 'POST' || !q.postData()) return route.fallback();
      if (x.clave) return route.fallback();
      if (saltar > 0) {
        saltar--;
        return route.fallback();
      }
      if (llega) {
        const r = await route.fetch();
        if (r.status() === 428) return route.fulfill({ response: r });
        x.estadoReal = r.status();
      }
      x.clave = q.headers()['idempotency-key'];
      if (colgado) pendiente = route;
      else await route.abort('connectionreset');
    });
    x.quitar = async () => {
      await pendiente?.abort().catch(() => {});
      await ctx.unroute(patron);
    };
    return x;
  }

  /** La sonda que se esperaba: una sola desde `desde`, a esa ruta, con la clave del envío perdido y con ese estado. */
  const unaSonda = (nombre, desde, ruta, clave, estado = 400) => {
    const n = sondas.slice(desde);
    caso(
      `${nombre}: una sonda sin cuerpo a ${ruta} con la clave del envío (${estado})`,
      n.length === 1 && n[0].ruta === ruta && n[0].clave === clave && n[0].estado === estado,
      JSON.stringify({ n, clave }),
    );
  };
  const sinSondas = (nombre, desde) =>
    caso(
      `${nombre}: no sale ninguna sonda`,
      sondas.length === desde,
      JSON.stringify(sondas.slice(desde)),
    );

  async function acceder(q, quien) {
    await q.getByLabel('Usuario').fill(quien.acceso);
    await q.getByLabel('Contraseña').fill(quien.contrasena);
    await q.getByRole('button', { name: 'Entrar' }).click();
    await q.getByRole('link', { name: 'Crédito', exact: true }).first().waitFor();
  }
  /** Recargar pierde la sesión y la memoria; el diario (localStorage) queda. */
  async function recargar(quien, antesDeEntrar) {
    await p.reload();
    await p.getByLabel('Usuario').waitFor();
    if (antesDeEntrar) await antesDeEntrar();
    await acceder(p, quien);
  }

  /** Escribe en el buscador de cliente y espera la respuesta del servidor (con la máquina cargada, una pausa fija no basta). */
  async function buscarCliente(q, campo) {
    const respuesta = q.waitForResponse(
      (r) => r.request().method() === 'GET' && r.url().includes('Fletes'),
    );
    await campo.fill('Fletes');
    await respuesta;
    await q.waitForTimeout(500);
  }

  async function aAbonos(q) {
    // Se sale y se vuelve: la lista se lee de nuevo.
    await irA(q, 'Caja', 'Mi turno');
    await irA(q, 'Crédito', 'Abonos');
    await q.locator('[data-nuevo]').waitFor();
    await ver50(q); // los abonos a revertir son los más antiguos (DEC-255)
  }
  async function filtrarCliente(q) {
    // Diseño 2026-12: el filtro de cliente de la lista es un solo combo; se escribe en él y salen las coincidencias del servidor.
    const combo = q
      .locator('[filtros] app-selector-tercero ui-selector')
      .first()
      .locator('input, [role=combobox]')
      .first();
    await combo.click();
    await buscarCliente(q, combo);
    await q.getByRole('option', { name: s.clienteSr.nombre, exact: true }).click();
    await q.waitForTimeout(800);
  }

  async function abrirAbono() {
    await aAbonos(p);
    await p.locator('[data-nuevo]').click();
  }
  async function capturarAbono(importe) {
    // Dentro del panel: la lista de atrás tiene un buscador de cliente igual y el panel puede tardar en pintarse.
    const panel = p.locator('app-abono-formulario app-selector-tercero');
    await buscarCliente(p, panel.getByPlaceholder('Nombre, teléfono o identificador'));
    await panel.locator('ui-selector button, ui-selector [role=combobox]').first().click();
    await p.getByRole('option', { name: s.clienteSr.nombre, exact: true }).click();
    await p.waitForTimeout(1000);
    await p.getByLabel('Importe del abono (pesos, con punto decimal)').fill(String(importe));
    await p.getByRole('button', { name: 'Cobrar abono' }).click();
    await p.locator('.cobro [data-forma="efectivo"] input').waitFor();
  }
  const enviarCobro = () => p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
  async function terminarAbono() {
    await p.locator('.cobro [data-nueva-venta]').click();
    await p.locator('[data-abono-registrado]').waitFor();
    await p.locator('[data-listo]').click();
    await p.locator('[data-abono-registrado]').waitFor({ state: 'detached' });
  }
  async function cerrarPanel() {
    await p.keyboard.press('Escape');
    await p.waitForTimeout(700);
  }

  await paso(
    'A. Abono: el servidor lo registra y la respuesta se pierde; «Consultar» dice que sí',
    async () => {
      await abrirAbono();
      await capturarAbono(11);
      const x = await perder(COBROS, { llega: true });
      const n = sondas.length;
      await enviarCobro();
      await p.locator('.cobro [data-por-confirmar]').waitFor();
      await foto(p, 'SR-A1-sin-respuesta');
      caso('A: el servidor sí lo registró (201)', x.estadoReal === 201, x.estadoReal);
      await p.locator('.cobro [data-consultar]').click();
      await p.locator('.cobro [data-registrado]').waitFor();
      caso('A: consultar lo da por registrado, sin cobrar de nuevo', true);
      sinSondas('A', n);
      await x.quitar();
      await terminarAbono();
    },
  );

  await paso(
    'B. Abono: el envío no llega; consulta 404, sonda 400 y se captura otra vez',
    async () => {
      await abrirAbono();
      await capturarAbono(12);
      const x = await perder(COBROS);
      const n = sondas.length;
      await enviarCobro();
      await p.locator('.cobro [data-por-confirmar]').waitFor();
      await p.locator('.cobro [data-consultar]').click();
      await p.locator('.cobro [data-no-registrado]').waitFor();
      await foto(p, 'SR-B1-no-quedo');
      unaSonda('B', n, COBROS, x.clave);
      caso(
        'B: tras el «no» no se ofrece repetir el envío cerrado (R3)',
        (await p.locator('.cobro [data-repetir]').count()) === 0,
      );
      await x.quitar();
      await p.locator('.cobro [data-cancelar-envio]').click();
      await p.locator('.cobro [data-cobrar]').click();
      await p.locator('.cobro [data-registrado]').waitFor();
      caso('B: la captura nueva se registra', true);
      await terminarAbono();
    },
  );

  await paso('C. Abono sin contestar: vence el plazo de 30 s y no se da por «no»', async () => {
    await abrirAbono();
    await capturarAbono(13);
    const x = await perder(COBROS, { colgado: true });
    const n = sondas.length;
    const t0 = Date.now();
    await enviarCobro();
    await p.locator('.cobro [data-por-confirmar]').waitFor({ timeout: 45_000 });
    const s30 = (Date.now() - t0) / 1000;
    caso('C: a los 30 s queda «sin respuesta»', s30 >= 28 && s30 <= 40, `${s30} s`);
    sinSondas('C: al vencer, sin que nadie consulte', n);
    await x.quitar();
    await p.locator('.cobro [data-reintentar]').click();
    await p.locator('.cobro [data-registrado]').waitFor();
    caso('C: «Reintentar con los mismos datos» lo registra una vez', true);
    await terminarAbono();
  });

  await paso('D. Abono que no llega y se recarga: al reabrir, consulta y sonda solas', async () => {
    await abrirAbono();
    await capturarAbono(14);
    const x = await perder(COBROS);
    await enviarCobro();
    await p.locator('.cobro [data-por-confirmar]').waitFor();
    await x.quitar();
    await recargar(s.cajeroSr);
    await aAbonos(p);
    caso(
      'D: la lista avisa del abono sin confirmar',
      await p
        .locator('[data-abono-en-duda]')
        .waitFor({ timeout: 5000 })
        .then(
          () => true,
          () => false,
        ),
    );
    const n = sondas.length;
    await p.locator('[data-nuevo]').click();
    await p
      .locator('[data-aviso]')
      .filter({ hasText: /no quedó|no se registr/i })
      .first()
      .waitFor();
    R.avisoD = limpio(await p.locator('[data-aviso]').first().innerText());
    await foto(p, 'SR-D1-recuperado');
    unaSonda('D', n, COBROS, x.clave);
    await cerrarPanel();
    await aAbonos(p);
    caso('D: la entrada quedó resuelta', (await p.locator('[data-en-duda]').count()) === 0);
  });

  await paso('E. C2: pasadas las 24 h de la clave no se sondea; manda la consulta', async () => {
    await abrirAbono();
    await capturarAbono(15);
    const x = await perder(COBROS);
    await enviarCobro();
    await p.locator('.cobro [data-por-confirmar]').waitFor();
    await x.quitar();
    const n = sondas.length;
    let envejecidas = 0;
    await recargar(s.cajeroSr, async () => {
      envejecidas = await p.evaluate((k) => {
        const l = JSON.parse(localStorage.getItem(k) ?? '[]');
        for (const e of l) e.enviadoEn = Date.now() - 25 * 3_600_000;
        localStorage.setItem(k, JSON.stringify(l));
        return l.length;
      }, DIARIO);
    });
    caso('E (C2): había una entrada que envejecer 25 h', envejecidas === 1, envejecidas);
    await abrirAbono();
    await p
      .locator('[data-aviso]')
      .filter({ hasText: /no quedó|no se registr/i })
      .first()
      .waitFor();
    sinSondas('E (C2)', n);
    await cerrarPanel();
    await aAbonos(p);
    caso(
      'E (C2): la entrada quedó resuelta por la consulta',
      (await p.locator('[data-en-duda]').count()) === 0,
    );
  });

  // ---- reversa ----
  const [r1, r2, r3, r4, r5, r6] = s.reversibles;
  async function abrirReversa(q, a) {
    await aAbonos(q);
    await filtrarCliente(q);
    await q.getByRole('button', { name: `Revertir el abono ${a.folio}`, exact: true }).click();
    await q.locator('app-reversa-abono [data-pagos]').waitFor();
  }
  async function enviarReversa() {
    await p
      .locator('app-reversa-abono ui-selector')
      .locator('button, [role=combobox]')
      .first()
      .click();
    await p.getByRole('option', { name: /Reversa de prueba/ }).click();
    await p.locator('app-reversa-abono [data-revertir]').click();
  }
  async function autorizar() {
    await autorizarAqui(p, s.supervisor, 'Abono capturado por error (recorrido)');
    await p.locator('[data-autorizar]').click();
  }
  /**
   * La reversa que no llegó dejó su autorización aprobada y sin usar: la siguiente, sin `autorizacionId`, la usa el servidor
   * (SPEC-CORE-002 §5.1, DEC-125). Se revierte sin volver a pedirla.
   */
  async function revertidoConLaAprobada(nombre) {
    const revertido = p.locator('app-reversa-abono [data-revertido]');
    await revertido.or(p.getByLabel('Acceso del autorizador')).first().waitFor();
    caso(
      `${nombre}: usa la autorización aprobada y sin usar, sin pedirla otra vez`,
      (await revertido.count()) === 1,
    );
    await revertido.waitFor();
  }
  async function listo() {
    await p.locator('app-reversa-abono [data-listo]').click();
    await p.locator('app-reversa-abono').waitFor({ state: 'detached' });
  }
  const avisoDe = async (q) =>
    limpio((await q.locator('app-reversa-abono [data-aviso-anterior]').allInnerTexts()).join(' '));

  await paso(
    'F. Reversa: el servidor la aplica y la respuesta se pierde; «Consultar» dice que sí',
    async () => {
      await abrirReversa(p, r1);
      const x = await perder(REEMBOLSOS, { llega: true });
      const n = sondas.length;
      await enviarReversa();
      await autorizar();
      await p.locator('app-reversa-abono [data-por-confirmar]').waitFor();
      const t = limpio(await p.locator('app-reversa-abono [data-por-confirmar]').innerText());
      caso(
        'F: el aviso habla de la reversa, no de un cobro',
        /reversa/i.test(t) && !/cobr/i.test(t),
        t,
      );
      await foto(p, 'SR-F1-reversa-sin-respuesta');
      caso(
        'F: el servidor sí la aplicó',
        x.estadoReal !== null && x.estadoReal < 300,
        x.estadoReal,
      );
      await p.locator('app-reversa-abono [data-consultar]').click();
      await p.locator('app-reversa-abono [data-revertido]').waitFor();
      caso('F: consultar la da por registrada', true);
      sinSondas('F', n);
      await x.quitar();
      await listo();
    },
  );

  await paso('G. Reversa que no llega: sonda a /pos/reembolsos y se repite', async () => {
    await abrirReversa(p, r2);
    const x = await perder(REEMBOLSOS, { saltar: 1 });
    const n = sondas.length;
    await enviarReversa();
    await autorizar();
    await p.locator('app-reversa-abono [data-por-confirmar]').waitFor();
    await p.locator('app-reversa-abono [data-consultar]').click();
    await p.locator('app-reversa-abono [data-no-registrado]').waitFor();
    await foto(p, 'SR-G1-reversa-no-quedo');
    unaSonda('G (C4: misma ruta)', n, REEMBOLSOS, x.clave);
    await x.quitar();
    await p.locator('app-reversa-abono [data-cancelar-envio]').click();
    await p.locator('app-reversa-abono [data-revertir]').click();
    await revertidoConLaAprobada('G: envío nuevo tras el «no»');
    await listo();
  });

  await paso('H. Reversa que no llega y se recarga: «Consultar» desde la lista', async () => {
    await abrirReversa(p, r3);
    const x = await perder(REEMBOLSOS, { saltar: 1 });
    await enviarReversa();
    await autorizar();
    await p.locator('app-reversa-abono [data-por-confirmar]').waitFor();
    await x.quitar();
    await recargar(s.cajeroSr);
    await aAbonos(p);
    await p.locator('[data-reversa-en-duda]').waitFor();
    await foto(p, 'SR-H1-lista-en-duda');
    const n = sondas.length;
    await p.locator('[data-consultar-reversas]').click();
    await p.locator('[data-resultado-reversa]').waitFor();
    const t = limpio(await p.locator('[data-resultado-reversa]').innerText());
    caso('H: la lista dice que no quedó registrada', /no quedó registrada/.test(t), t);
    unaSonda('H', n, REEMBOLSOS, x.clave);
    caso(
      'H: el aviso de envío sin confirmar desaparece',
      (await p.locator('[data-en-duda]').count()) === 0,
    );
    await abrirReversa(p, r3);
    await enviarReversa();
    await revertidoConLaAprobada('H: envío nuevo');
    await listo();
  });

  await paso('I. C3 y otra pestaña: esperando la autorización no se sondea', async () => {
    await abrirReversa(p, r4);
    const n = sondas.length;
    await enviarReversa();
    await p.getByLabel('Acceso del autorizador').waitFor();
    const q = await ctx.newPage();
    q.on('pageerror', (e) => observado.consola.push({ quien: 'otra-pestaña', texto: String(e) }));
    await q.goto(base + '/');
    await acceder(q, s.cajeroSr);
    await aAbonos(q);
    await q.locator('[data-consultar-reversas]').click();
    await q.locator('[data-resultado-reversa]').waitFor();
    const lista = limpio(await q.locator('[data-resultado-reversa]').innerText());
    caso(
      'I: desde la lista de la otra pestaña: «en curso en otra pestaña»',
      /otra pestaña/.test(lista),
      lista,
    );
    await abrirReversa(q, r4);
    await q.locator('app-reversa-abono [data-aviso-anterior]').waitFor();
    const t = await avisoDe(q);
    caso(
      'I: al abrir esa reversa allí se dice y se bloquea',
      /otra pestaña/.test(t) && (await q.locator('app-reversa-abono [data-revertir]').isDisabled()),
      t,
    );
    await foto(q, 'SR-I1-otra-pestana');
    sinSondas('I (C3)', n);
    await q.close();
    await autorizar();
    await p.locator('app-reversa-abono [data-revertido]').waitFor();
    caso('I: la primera pestaña termina la reversa tras autorizar', true);
    sinSondas('I (C3), al terminar', n);
    await listo();
  });

  await paso('J. C4: otra persona en el mismo equipo no sondea con la clave ajena', async () => {
    await abrirReversa(p, r5);
    const x = await perder(REEMBOLSOS, { saltar: 1 });
    await enviarReversa();
    await autorizar();
    await p.locator('app-reversa-abono [data-por-confirmar]').waitFor();
    await x.quitar();
    const n = sondas.length;
    await recargar(s.supervisor);
    await aAbonos(p);
    caso(
      'J (C4): a la otra persona no se le avisa de un envío ajeno',
      (await p.locator('[data-en-duda]').count()) === 0,
    );
    await abrirReversa(p, r5);
    await p.waitForTimeout(1500);
    caso('J (C4): ni al abrir esa reversa', (await avisoDe(p)) === '', await avisoDe(p));
    sinSondas('J (C4)', n);
    await cerrarPanel();
    await recargar(s.cajeroSr);
    await abrirReversa(p, r5);
    await p
      .locator('app-reversa-abono [data-aviso-anterior]')
      .filter({ hasText: 'no quedó registrada' })
      .waitFor();
    unaSonda('J: de vuelta quien envió', n, REEMBOLSOS, x.clave);
    await enviarReversa();
    await revertidoConLaAprobada('J: envío nuevo');
    await listo();
  });

  await paso(
    'K. C1: la sonda recibe 403 (simulado en el navegador) y queda «desconocido»',
    async () => {
      await abrirReversa(p, r6);
      const x = await perder(REEMBOLSOS, { saltar: 1 });
      await enviarReversa();
      await autorizar();
      await p.locator('app-reversa-abono [data-por-confirmar]').waitFor();
      await x.quitar();
      // Se recarga con el 403 ya puesto: al reabrir, la sonda sale sola, sin cuerpo.
      simular403 = true;
      const patron = `**/api/v1${REEMBOLSOS}`;
      await ctx.route(patron, (route) =>
        route.request().postData()
          ? route.fallback()
          : route.fulfill({
              status: 403,
              contentType: 'application/json',
              body: '{"error":{"codigo":"core.sin_permiso","mensaje":"Sin permiso (simulado)"}}',
            }),
      );
      await recargar(s.cajeroSr);
      let n = sondas.length;
      await abrirReversa(p, r6);
      await p.locator('app-reversa-abono [data-consultar-anterior]').waitFor();
      await foto(p, 'SR-K1-desconocido');
      caso(
        'K (C1): sigue «sin respuesta» y no se puede repetir',
        (await p.locator('app-reversa-abono [data-no-registrado]').count()) === 0 &&
          (await p.locator('app-reversa-abono [data-revertir]').isDisabled()),
        await avisoDe(p),
      );
      unaSonda('K (C1)', n, REEMBOLSOS, x.clave, 403);
      const quedan = await p.evaluate(
        (k) => JSON.parse(localStorage.getItem(k) ?? '[]').length,
        DIARIO,
      );
      caso('K (C1): la entrada del diario no se borra', quedan === 1, quedan);
      await ctx.unroute(patron);
      simular403 = false;
      n = sondas.length;
      await p.locator('app-reversa-abono [data-consultar-anterior]').click();
      await p
        .locator('app-reversa-abono [data-aviso-anterior]')
        .filter({ hasText: 'no quedó registrada' })
        .waitFor();
      unaSonda('K: se puede volver a sondear', n, REEMBOLSOS, x.clave);
      await enviarReversa();
      await revertidoConLaAprobada('K: envío nuevo');
      await listo();
    },
  );
}
