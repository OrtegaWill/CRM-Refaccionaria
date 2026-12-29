// Guion de las pantallas de entrada de la PC (IT-1075). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. La copia de la
// aplicación lleva `pcConParDeClaves` encendida. Cada contexto del navegador es otra computadora (su propio IndexedDB): las que entran
// por HTTP no traen certificado («PC sin identidad» y la activación en el navegador, como `pcs`); las que entran por el punto HTTPS del
// recorrido presentan un certificado de cliente inventado, y el servidor las reconoce (o no) por su huella. Lo que hace «otra sesión»
// (suspender, reactivar, revocar) va por la API con el token del administrador. Anota lo que ve; `equipo.mjs` compara con la API y la
// base. Nunca `page.goto` después de entrar.
import { cuerpoDe } from './cuerpo-de.mjs';
import { base, deDonde, foto, irA, limpio, observado, paso, registrar } from './lib.mjs';

// Textos literales del producto (activar-pc.ts, dispositivo.servicio.ts, syn.mensajes.ts, sesion/mensajes.ts y las plantillas).
const FALTA_CODIGO = 'Escribe el código de 8 dígitos que te dio el administrador.';
const CODIGO_NO_VALIDO =
  'El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos. Pide un código nuevo al administrador.';
const PC_SIN_IDENTIDAD =
  'Esta computadora no está autorizada. Si abriste otra cuenta de Windows, vuelve a la de siempre. Si no, pide un código al administrador y ejecuta «Autorizar equipo».';
const MOTIVOS = {
  suspendida: {
    texto:
      'Este equipo está suspendido. Pide al administrador que lo reactive. No necesitas un código.',
    tono: 'advertencia',
  },
  revocada: {
    texto: 'Se retiró la autorización de este equipo. Para usarlo otra vez, pide un código nuevo.',
    tono: 'peligro',
  },
  'no-reconocida': {
    texto:
      'El certificado de este equipo no está registrado en esta sucursal. Pide ayuda al administrador.',
    tono: 'peligro',
  },
};
const TERMINAL_RECHAZADA =
  'Esta PC ya no está autorizada para operar. Lo que usted tenía capturado se conserva en pantalla, pero no se puede continuar desde aquí. Avise al administrador para que la autorice.';
const AYUDA_SUSPENDIDA =
  'Esta PC está suspendida. Pide al administrador que la reactive: no hace falta activarla otra vez.';
const AYUDA_REVOCADA =
  'Esta PC ya no está autorizada en el sistema. Puedes activarla de nuevo con un código nuevo del administrador.';
const SIN_CAPTURA = 'No hay nada capturado sin guardar.';
const NO_ADMITIDO =
  'El tipo de esta PC no incluye ese módulo. Úselo desde otra PC de la sucursal o pida al administrador que cambie el tipo de esta PC.';

let R;
let S;
/** La computadora con certificado que pasa del paso I al J (fuera de `R`, que se guarda como JSON). */
let suspendidaAbierta = null;
const caso = (nombre, ok, detalle = '') =>
  R.casos.push({ nombre, ok: Boolean(ok), detalle: ok ? '' : String(detalle).slice(0, 600) });
const json = (x) => JSON.stringify(x ?? null);
/** Aparece en 3 s (lo que sale tras un clic no está en el mismo instante). */
const aparece = (l, timeout = 3000) =>
  l
    .waitFor({ timeout })
    .then(() => true)
    .catch(() => false);
const esUrlDe = (re) => (r) => re.test(new URL(r.url()).pathname);
const SYN_EQUIPO = /\/api\/v1\/syn\/equipo$/;

const PERMISOS = /\/api\/v1\/core\/sesiones\/permisos$/;

/** Peticiones `/api/` de cada página que aún no terminan, y cuándo cambió esa cuenta por última vez. */
const enVuelo = new WeakMap();

function contarEnVuelo(p) {
  const cuenta = { pendientes: new Set(), cambio: Date.now() };
  enVuelo.set(p, cuenta);
  const esApi = (q) => new URL(q.url()).pathname.startsWith('/api/');
  p.on('request', (q) => {
    if (!esApi(q)) return;
    cuenta.pendientes.add(q);
    cuenta.cambio = Date.now();
  });
  for (const fin of ['requestfinished', 'requestfailed'])
    p.on(fin, (q) => {
      if (cuenta.pendientes.delete(q)) cuenta.cambio = Date.now();
    });
}

/**
 * Espera a que la página lleve `reposo` ms sin peticiones `/api/` en vuelo. Sin esto, lo que el inicio aún está pidiendo llega
 * después de suspender o revocar la PC: recibe 403, abre el diálogo y tapa el siguiente clic.
 */
async function apiEnReposo(p, { reposo = 500, tope = 15000 } = {}) {
  const cuenta = enVuelo.get(p);
  const limite = Date.now() + tope;
  while (cuenta.pendientes.size > 0 || Date.now() - cuenta.cambio < reposo) {
    if (Date.now() > limite)
      throw new Error(
        `Las peticiones /api/ no quedaron en reposo en ${tope} ms; pendientes: ` +
          ([...cuenta.pendientes].map((q) => `${q.method()} ${q.url()}`).join(', ') ||
            'ninguna (se siguen lanzando nuevas)'),
      );
    await p.waitForTimeout(50);
  }
}

/**
 * Una computadora: contexto propio a 1280×720, con el mismo registro de consola y red que `entrar` (que no sirve: espera el inicio de
 * sesión). Con `certificado`, entra por el punto HTTPS del recorrido presentando ese certificado de cliente.
 */
async function abrir(navegador, nombre, certificado) {
  const ctx = await navegador.newContext({
    viewport: { width: 1280, height: 720 },
    locale: 'es-MX',
    ...(certificado
      ? {
          // El servidor del recorrido sirve HTTPS con un certificado inventado.
          ignoreHTTPSErrors: true,
          clientCertificates: [
            { origin: S.https, certPath: certificado.cert, keyPath: certificado.key },
          ],
        }
      : {}),
  });
  const p = await ctx.newPage();
  const origen = certificado ? S.https : base;
  registrar(nombre, p);
  contarEnVuelo(p);
  p.on('console', (m) => {
    if (
      m.type() === 'error' &&
      // Por HTTPS (HTTP/2) el estado llega sin texto: «404 ()». Los 404 inesperados los cuenta `respuestas404`.
      !/\b404 \((Not Found)?\)|\b428 \(Precondition Required\)/.test(m.text()) &&
      // El certificado del servidor del recorrido es inventado: `ignoreHTTPSErrors` cubre las páginas, pero el
      // navegador no deja registrar el service worker con él. Es del entorno, no de la aplicación.
      !(
        certificado &&
        /^An SSL certificate error occurred when fetching the script\.$/.test(m.text())
      ) &&
      !(observado.esperadoConsola && observado.esperadoConsola.test(m.text()))
    )
      observado.consola.push({ quien: nombre, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien: nombre, texto: 'pageerror: ' + String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r.url().replace(origen, '');
    observado.ultimas.push(`${nombre} ${r.request().method()} ${r.status()} ${u.slice(0, 140)}`);
    if (observado.ultimas.length > 400) observado.ultimas.splice(0, 200);
    if (r.status() >= 500) observado.http5xx.push({ quien: nombre, estado: r.status(), url: u });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(u))
      observado.respuestas404.push({ quien: nombre, url: u });
  });
  const peticiones = [];
  p.on('request', (q) => peticiones.push(`${q.method()} ${new URL(q.url()).pathname}`));
  return { ctx, p, origen, peticiones };
}

/** Lo que hace «otra sesión»: el administrador, por la API, desde la terminal de desarrollo. */
async function otraSesion(metodo, ruta) {
  const r = await fetch(S.api + ruta, {
    method: metodo,
    headers: {
      'Content-Type': 'application/json',
      'X-Dispositivo': S.otraSesion.terminal,
      Authorization: `Bearer ${S.otraSesion.token}`,
      ...(metodo !== 'GET' ? { 'Idempotency-Key': crypto.randomUUID() } : {}),
    },
  });
  const texto = await r.text();
  if (!r.ok) throw new Error(`${metodo} ${ruta} -> ${r.status}: ${texto.slice(0, 300)}`);
  return texto ? JSON.parse(texto) : null;
}

/** Cambia el estado de una PC desde otra sesión y anota lo que la API dice de ella en ese momento. */
async function cambiar(clave, accion) {
  const id = S.ids[clave];
  if (accion) await otraSesion('POST', `/syn/dispositivos/${id}/${accion}`);
  const d = await otraSesion('GET', `/syn/dispositivos/${id}`);
  R.momentos.push({ pc: clave, estado: d.estado, metodo: d.metodo });
  return d;
}

/** Escribe usuario y contraseña y entra; devuelve la petición de permisos (su X-Dispositivo y los módulos de la PC). */
async function iniciarSesion(p, persona) {
  await p.getByLabel('Usuario').waitFor();
  await p.getByLabel('Usuario').fill(persona.acceso);
  await p.getByLabel('Contraseña').fill(persona.contrasena);
  const permisos = p.waitForResponse(esUrlDe(PERMISOS));
  await p.getByRole('button', { name: 'Entrar' }).click();
  await p.locator('app-tablero-de-inicio h1').waitFor(); // Inicio del diseño 2026-12
  const r = await permisos;
  const entrada = {
    dispositivo: r.request().headers()['x-dispositivo'] ?? null,
    modulos: (await r.json().catch(() => ({}))).modulosDeLaPc ?? null,
  };
  await apiEnReposo(p);
  return entrada;
}

/** La activación en el navegador con un código; deja la pantalla en el inicio de sesión. */
async function activar(p, codigo, nombre) {
  await p.getByLabel('Código de activación').fill(codigo);
  await p.getByLabel('Nombre de esta computadora (opcional)').fill(nombre);
  await p.getByRole('button', { name: 'Activar esta computadora' }).click();
  await p.getByLabel('Usuario').waitFor();
}

/** «Este equipo no puede entrar» con su motivo: texto, tono, y ni inicio de sesión ni activación. */
async function revisarEquipoNoAutorizado(p, motivo, etiqueta) {
  const titulo = p.getByRole('heading', { name: 'Este equipo no puede entrar' });
  await titulo.waitFor();
  const aviso = p.locator('ui-aviso[data-motivo]');
  const leido = {
    motivo: await aviso.getAttribute('data-motivo'),
    tono: await aviso.getAttribute('data-tono'),
    texto: limpio(await aviso.innerText()),
  };
  caso(`${etiqueta}: el aviso es del motivo ${motivo}`, leido.motivo === motivo, json(leido));
  caso(
    `${etiqueta}: tono ${MOTIVOS[motivo].tono}`,
    leido.tono === MOTIVOS[motivo].tono,
    json(leido),
  );
  caso(`${etiqueta}: texto exacto`, leido.texto === MOTIVOS[motivo].texto, leido.texto);
  caso(
    `${etiqueta}: ni inicio de sesión ni activación`,
    (await p.getByLabel('Usuario').count()) === 0 &&
      (await p.getByLabel('Código de activación').count()) === 0 &&
      (await p.getByRole('heading', { name: 'Activar esta computadora' }).count()) === 0 &&
      (await p.locator('[data-pc-sin-identidad]').count()) === 0,
  );
  caso(
    `${etiqueta}: ofrece «Volver a comprobar»`,
    (await p.getByRole('button', { name: 'Volver a comprobar', exact: true }).count()) === 1,
  );
  caso(
    `${etiqueta}: el foco está en el título`,
    (await p.evaluate(() => document.activeElement?.id)) === 'titulo-equipo',
  );
  await foto(p, `equipo/${etiqueta}`);
}

/** El diálogo «Esta PC no está autorizada» tras un rechazo a media sesión (provocado con una navegación que pide datos). */
async function rechazoAMediaSesion(p, seccion) {
  observado.esperadoConsola = /\b403\b/;
  await irA(p, seccion);
  const d = p.getByRole('dialog', { name: 'Esta PC no está autorizada' });
  await d.waitFor();
  return d;
}

export async function recorrer({ navegador, siembra }) {
  S = siembra;
  R = observado.datos = { casos: [], momentos: [], equipo: {}, cabeceras: {} };
  const PC = S.nombres;

  // ── Computadora 1: sin certificado, se activa en el navegador; la suspenden y la revocan a media sesión. ──
  const uno = await abrir(navegador, 'equipo-mostrador');
  const p = uno.p;

  await paso(
    'A. Sin identidad: aviso «PC sin identidad» sobre «Activar esta computadora»',
    async () => {
      const consulta = p.waitForResponse(esUrlDe(SYN_EQUIPO));
      await p.goto(base + '/');
      R.equipo.sinCertificado = await cuerpoDe(p, await consulta);
      await p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
      const aviso = p.locator('[data-pc-sin-identidad]');
      caso('«PC sin identidad»: aparece con sin-certificado', await aparece(aviso));
      caso(
        '«PC sin identidad»: texto exacto',
        limpio(await aviso.innerText()) === PC_SIN_IDENTIDAD,
        await aviso.innerText(),
      );
      caso(
        '«PC sin identidad»: tono advertencia',
        (await aviso.getAttribute('data-tono')) === 'advertencia',
      );
      caso(
        '«PC sin identidad»: compacto, sin «Este equipo no puede entrar» ni «Volver a comprobar»',
        (await p.getByRole('heading', { name: 'Este equipo no puede entrar' }).count()) === 0 &&
          (await p.getByRole('button', { name: 'Volver a comprobar' }).count()) === 0,
      );
      caso(
        'Sin identidad no se ofrece el inicio de sesión',
        (await p.getByLabel('Usuario').count()) === 0,
      );
      // No tapa la activación: el aviso queda encima de la tarjeta y el botón recibe el clic en su centro.
      const cajas = await p.evaluate(() => {
        const r = (s) => document.querySelector(s)?.getBoundingClientRect().toJSON() ?? null;
        const b = document.querySelector('app-activar-pc button[type=submit]');
        const c = b?.getBoundingClientRect();
        const arriba = c
          ? document.elementFromPoint(c.left + c.width / 2, c.top + c.height / 2)
          : null;
        return {
          aviso: r('[data-pc-sin-identidad]'),
          tarjeta: r('app-activar-pc form'),
          botonLibre: Boolean(b && arriba && (arriba === b || b.contains(arriba))),
        };
      });
      caso(
        '«PC sin identidad» no se encima con la tarjeta de activación',
        cajas.aviso && cajas.tarjeta && cajas.aviso.bottom <= cajas.tarjeta.top + 1,
        json(cajas),
      );
      caso('El botón «Activar esta computadora» queda libre', cajas.botonLibre, json(cajas));
      await foto(p, 'equipo/sin-identidad');
    },
  );

  await paso('B. Activar: código que falta y código rechazado (un solo mensaje)', async () => {
    const antes = uno.peticiones.filter((x) => x.endsWith('/syn/activacion')).length;
    await p.getByRole('button', { name: 'Activar esta computadora' }).click();
    caso(
      'Sin código pide los 8 dígitos',
      await aparece(p.getByText(FALTA_CODIGO, { exact: true })),
    );
    await p.waitForTimeout(300);
    caso(
      'Sin código no llama al servidor',
      uno.peticiones.filter((x) => x.endsWith('/syn/activacion')).length === antes,
    );
    observado.esperadoConsola = /\b422\b/;
    const respuesta = p.waitForResponse(esUrlDe(/\/api\/v1\/syn\/activacion$/));
    await p.getByLabel('Código de activación').fill(S.codigos.rechazado);
    await p.getByRole('button', { name: 'Activar esta computadora' }).click();
    const r = await respuesta;
    await p.locator('app-activar-pc [data-error]').waitFor();
    observado.esperadoConsola = null;
    caso('Código rechazado: el servidor responde 422', r.status() === 422, r.status());
    const mensajes = await p
      .locator('app-activar-pc [role=alert], app-activar-pc [data-error]')
      .allInnerTexts();
    caso(
      'Código rechazado: un solo mensaje, el del código no válido',
      mensajes.length === 1 && limpio(mensajes[0]) === CODIGO_NO_VALIDO,
      json(mensajes),
    );
    caso(
      'Código rechazado: ya no se muestra el de «falta el código»',
      (await p.getByText(FALTA_CODIGO, { exact: true }).count()) === 0,
    );
    caso(
      'Código rechazado: sigue en la activación, sin inicio de sesión',
      (await p.getByRole('heading', { name: 'Activar esta computadora' }).count()) === 1 &&
        (await p.getByLabel('Usuario').count()) === 0,
    );
    await foto(p, 'equipo/codigo-rechazado');
  });

  await paso('C. Activación correcta: pasa al inicio de sesión y entra', async () => {
    await activar(p, S.codigos.mostrador, PC.mostrador);
    caso(
      'Activada: el aviso y la activación desaparecen',
      (await p.locator('[data-pc-sin-identidad]').count()) === 0 &&
        (await p.getByRole('heading', { name: 'Activar esta computadora' }).count()) === 0,
    );
    await foto(p, 'equipo/inicio-de-sesion');
    R.cabeceras.mostrador = (await iniciarSesion(p, S.supervisor)).dispositivo;
    await cambiar('mostrador');
  });

  await paso(
    'D. Suspendida a media sesión: «Esta PC no está autorizada» y reactivación',
    async () => {
      await cambiar('mostrador', 'suspender');
      const d = await rechazoAMediaSesion(p, 'Catálogo');
      const texto = limpio(await d.innerText());
      caso('Suspendida: explica que la PC ya no opera', texto.includes(TERMINAL_RECHAZADA), texto);
      caso(
        'Suspendida: pide reactivarla, sin activar otra vez',
        limpio(
          await d
            .locator('[data-ayuda-suspendida]')
            .innerText()
            .catch(() => ''),
        ) === AYUDA_SUSPENDIDA,
        texto,
      );
      caso(
        'Suspendida: no ofrece «Activar de nuevo»',
        (await d.getByRole('button', { name: 'Activar de nuevo' }).count()) === 0,
      );
      caso('Suspendida: no pide contraseña', (await d.getByLabel(/Contraseña/).count()) === 0);
      await foto(p, 'equipo/suspendida-a-media-sesion');
      await cambiar('mostrador', 'reactivar');
      await d.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();
      observado.esperadoConsola = null;
      await iniciarSesion(p, S.supervisor);
      caso('Reactivada, la misma PC vuelve a entrar con su identidad', true);
    },
  );

  await paso(
    'E. Revocada a media sesión: «Activar de nuevo», su confirmación y otra activación',
    async () => {
      await cambiar('mostrador', 'revocar');
      let d = await rechazoAMediaSesion(p, 'Catálogo');
      caso(
        'Revocada: explica que puede activarse con un código nuevo',
        limpio(
          await d
            .locator('[data-ayuda-revocada]')
            .innerText()
            .catch(() => ''),
        ) === AYUDA_REVOCADA,
        await d.innerText(),
      );
      const activarDeNuevo = d.getByRole('button', { name: 'Activar de nuevo', exact: true });
      caso('Revocada: ofrece «Activar de nuevo»', (await activarDeNuevo.count()) === 1);
      await foto(p, 'equipo/revocada-a-media-sesion');
      await activarDeNuevo.click();
      const confirmar = p.getByRole('alertdialog', { name: '¿Activar esta PC de nuevo?' });
      await confirmar.waitFor();
      const texto = limpio(await confirmar.innerText());
      caso(
        'La confirmación dice que se borra la identidad',
        texto.includes('Se borrará la identidad'),
        texto,
      );
      caso('Sin nada capturado lo dice', texto.includes(SIN_CAPTURA), texto);
      caso(
        'El foco cae en «Seguir aquí», no en lo destructivo',
        (await p.evaluate(() => document.activeElement?.textContent?.trim())) === 'Seguir aquí',
      );
      await foto(p, 'equipo/activar-de-nuevo');
      await confirmar.getByRole('button', { name: 'Seguir aquí', exact: true }).click();
      d = p.getByRole('dialog', { name: 'Esta PC no está autorizada' });
      caso('«Seguir aquí» vuelve al aviso sin borrar nada', await aparece(d));
      await d.getByRole('button', { name: 'Activar de nuevo', exact: true }).click();
      await confirmar.waitFor();
      await confirmar
        .getByRole('button', { name: 'Borrar y activar de nuevo', exact: true })
        .click();
      await p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
      observado.esperadoConsola = null;
      caso(
        'Tras borrar, vuelve la activación con el aviso «PC sin identidad»',
        await aparece(p.locator('[data-pc-sin-identidad]')),
      );
      await activar(p, S.codigos.deNuevo, PC.deNuevo);
      R.cabeceras.deNuevo = (await iniciarSesion(p, S.supervisor)).dispositivo;
      await cambiar('deNuevo');
      await uno.ctx.close();
    },
  );

  await paso('F. Si la consulta del equipo falla, no se afirma «PC sin identidad»', async () => {
    const f = await abrir(navegador, 'equipo-sin-respuesta');
    observado.esperadoConsola = /ERR_FAILED/;
    await f.p.route('**/api/v1/syn/equipo', (r) => r.abort());
    await f.p.goto(base + '/');
    await f.p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
    await f.p.waitForTimeout(500);
    caso(
      'Con la consulta caída: la activación, sin el aviso «PC sin identidad»',
      (await f.p.locator('[data-pc-sin-identidad]').count()) === 0,
    );
    observado.esperadoConsola = null;
    await f.ctx.close();
  });

  await paso('G. PC de almacén: Venta lleva a «Módulo no disponible en esta PC»', async () => {
    const a = await abrir(navegador, 'equipo-almacen');
    await a.p.goto(base + '/');
    await a.p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
    await activar(a.p, S.codigos.almacen, PC.almacen);
    const entrada = await iniciarSesion(a.p, S.supervisor);
    R.cabeceras.almacen = entrada.dispositivo;
    R.modulosAlmacen = entrada.modulos;
    await cambiar('almacen');
    await a.p.getByRole('link', { name: 'Existencias', exact: true }).first().waitFor();
    caso(
      'El riel de la PC de almacén no ofrece Venta',
      (await a.p.getByRole('link', { name: 'Venta', exact: true }).count()) === 0,
    );
    // La dirección escrita a mano, sin recargar (recargar perdería la sesión): el enrutador la recibe como «atrás/adelante».
    const antes = a.peticiones.length;
    await a.p.evaluate(() => {
      history.pushState({}, '', '/venta');
      dispatchEvent(new PopStateEvent('popstate'));
    });
    await a.p.waitForURL(/\/modulo-no-admitido\?seccion=venta$/);
    const vacio = a.p.locator('ui-estado-vacio');
    await vacio.waitFor();
    caso(
      'El título dice la sección',
      limpio(await a.p.locator('app-modulo-no-admitido h1').innerText()) === 'Venta',
    );
    caso(
      'Dice que esta PC no abre Venta',
      (await a.p.getByText('Esta PC no abre Venta', { exact: true }).count()) === 1,
      await vacio.innerText(),
    );
    caso(
      'Explica que es el tipo de la PC',
      limpio(await vacio.innerText()).includes(NO_ADMITIDO),
      await vacio.innerText(),
    );
    caso(
      'No pidió nada de ventas al servidor',
      !a.peticiones.slice(antes).some((x) => /\/api\/v1\/(ven|pos)\//.test(x)),
      json(a.peticiones.slice(antes)),
    );
    await foto(a.p, 'equipo/modulo-no-admitido');
    await a.p.getByRole('button', { name: 'Volver al inicio', exact: true }).click();
    caso(
      '«Volver al inicio» lleva al inicio',
      await aparece(a.p.locator('app-tablero-de-inicio h1'), 10000),
    );
    await a.ctx.close();
  });

  // ── Computadoras con certificado de cliente, por el punto HTTPS del recorrido. ──
  for (const [clave, motivo] of [
    ['desconocido', 'no-reconocida'],
    ['revocada', 'revocada'],
  ])
    await paso(`H. Certificado «${clave}»: «Este equipo no puede entrar» (${motivo})`, async () => {
      const e = await abrir(navegador, `equipo-${clave}`, S.certificados[clave]);
      const consulta = e.p.waitForResponse(esUrlDe(SYN_EQUIPO));
      await e.p.goto(S.https + '/');
      R.equipo[clave] = await cuerpoDe(e.p, await consulta);
      await revisarEquipoNoAutorizado(e.p, motivo, `equipo-${motivo}`);
      await e.ctx.close();
    });

  await paso(
    'I. Certificado suspendido: motivo, «Volver a comprobar» tras reactivar y entrada',
    async () => {
      const e = await abrir(navegador, 'equipo-suspendida', S.certificados.suspendida);
      const q = e.p;
      let consulta = q.waitForResponse(esUrlDe(SYN_EQUIPO));
      await q.goto(S.https + '/');
      R.equipo.suspendida = await cuerpoDe(q, await consulta);
      await revisarEquipoNoAutorizado(q, 'suspendida', 'equipo-suspendida');
      await cambiar('suspendida', 'reactivar');
      consulta = q.waitForResponse(esUrlDe(SYN_EQUIPO));
      await q.getByRole('button', { name: 'Volver a comprobar', exact: true }).click();
      R.equipo.reactivada = await cuerpoDe(q, await consulta);
      caso(
        'Reactivada: «Volver a comprobar» deja ver el inicio de sesión',
        await aparece(q.getByLabel('Usuario'), 10000),
      );
      caso(
        'Reactivada: sin aviso de PC ni activación',
        (await q.locator('[data-pc-sin-identidad]').count()) === 0 &&
          (await q.getByLabel('Código de activación').count()) === 0,
      );
      const antes = e.peticiones.length;
      R.cabeceras.suspendida = (await iniciarSesion(q, S.supervisor)).dispositivo;
      caso(
        'Autorizada por certificado: entra sin desafío',
        !e.peticiones.slice(antes).some((x) => x.endsWith('/syn/desafios')),
        json(e.peticiones.slice(antes)),
      );
      suspendidaAbierta = e;
    },
  );

  await paso(
    'J. Certificado suspendido a media sesión: aviso del equipo, cierre y nuevo intento',
    async () => {
      const e = suspendidaAbierta;
      if (!e) throw new Error('El paso I no dejó abierta la computadora con certificado');
      const q = e.p;
      await cambiar('suspendida', 'suspender');
      const d = await rechazoAMediaSesion(q, 'Catálogo');
      const aviso = d.locator('[data-aviso-equipo]');
      caso(
        'Por certificado: el aviso del equipo suspendido',
        limpio(await aviso.innerText().catch(() => '')) === MOTIVOS.suspendida.texto &&
          (await aviso.getAttribute('data-tono')) === 'advertencia',
        await d.innerText(),
      );
      caso(
        'Por certificado: ni «Activar de nuevo» ni la ayuda del método anterior',
        (await d.getByRole('button', { name: 'Activar de nuevo' }).count()) === 0 &&
          (await d.locator('[data-ayuda-suspendida]').count()) === 0,
      );
      await foto(q, 'equipo/suspendida-por-certificado-a-media-sesion');
      await d.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();
      await q.getByLabel('Usuario').waitFor();
      // Con la PC aún suspendida, el intento de entrar recibe 403 y la aplicación vuelve a preguntar por el equipo (IT-893).
      await q.getByLabel('Usuario').fill(S.supervisor.acceso);
      await q.getByLabel('Contraseña').fill(S.supervisor.contrasena);
      const consulta = q.waitForResponse(esUrlDe(SYN_EQUIPO));
      await q.getByRole('button', { name: 'Entrar' }).click();
      await consulta;
      caso(
        'Entrar con la PC suspendida lleva a «Este equipo no puede entrar»',
        await aparece(q.getByRole('heading', { name: 'Este equipo no puede entrar' }), 10000),
      );
      caso(
        '…con el motivo suspendida',
        (await q
          .locator('ui-aviso[data-motivo]')
          .getAttribute('data-motivo')
          .catch(() => null)) === 'suspendida',
      );
      observado.esperadoConsola = null;
      await e.ctx.close();
    },
  );
}
