// Guion de Administración > PCs (IT-1072). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. La copia de la aplicación
// lleva `pcConParDeClaves` encendida: el navegador primero se activa como PC con el código que sembró `pcs.mjs` y entra con la
// prueba de posesión, así que en la lista hay una PC propia de verdad. Anota lo que ve; las comprobaciones contra la API y la
// base las hace `pcs.mjs` del orquestador. Nunca `page.goto` después de entrar.
import { base, deDonde, foto, irA, limpio, observado, paso, registrar, ver50 } from './lib.mjs';

const FALTA_CODIGO = 'Escriba el código de 8 dígitos que le dio el administrador.';
const NOMBRE_REPETIDO = 'Ya existe una PC con ese nombre en esta sucursal.';
const AUTORIZAR_REPETIDO =
  'Ya existe otra PC con ese nombre en esta sucursal. Renombre una de las dos y vuelva a autorizar.';
const AYUDA_SUSPENDIDA =
  'Para autorizarla de nuevo, reactívela si va a seguir en uso, o revóquela si se reemplaza.'; // IT-1064
const COLUMNAS = [
  'Nombre',
  'Tipo',
  'Estado',
  'Método',
  'Protección',
  'Código sin usar',
  'Última actividad',
  'Acciones',
];

let R;
const caso = (nombre, ok, detalle = '') =>
  R.casos.push({ nombre, ok: Boolean(ok), detalle: ok ? '' : String(detalle).slice(0, 600) });
const json = (x) => JSON.stringify(x ?? null);
/** Aparece en 3 s (lo que sale tras un clic no está en el mismo instante). */
const aparece = (l) =>
  l
    .waitFor({ timeout: 3000 })
    .then(() => true)
    .catch(() => false);

/** Un contexto propio, a 1280×720, con el mismo registro de consola y red que `entrar` (que no sirve: espera el inicio de sesión). */
async function abrir(navegador, nombre) {
  const ctx = await navegador.newContext({
    viewport: { width: 1280, height: 720 },
    locale: 'es-MX',
  });
  const p = await ctx.newPage();
  registrar(nombre, p);
  p.on('console', (m) => {
    if (
      m.type() === 'error' &&
      !/\b404 \(Not Found\)|\b428 \(Precondition Required\)/.test(m.text()) &&
      !(observado.esperadoConsola && observado.esperadoConsola.test(m.text()))
    )
      observado.consola.push({ quien: nombre, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien: nombre, texto: 'pageerror: ' + String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r.url().replace(base, '');
    if (r.status() >= 500) observado.http5xx.push({ quien: nombre, estado: r.status(), url: u });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(u))
      observado.respuestas404.push({ quien: nombre, url: u });
  });
  // Las acciones que llegan al servidor: Cancelar no debe mandar ninguna.
  p.on('request', (q) => {
    const u = q.url().replace(base, '');
    if (q.method() !== 'GET' && /\/syn\/dispositivos/.test(u))
      R.acciones.push(`${q.method()} ${u}`);
  });
  return { ctx, p };
}

async function iniciarSesion(p, persona) {
  await p.getByLabel('Usuario').waitFor();
  await p.getByLabel('Usuario').fill(persona.acceso);
  await p.getByLabel('Contraseña').fill(persona.contrasena);
  await p.getByRole('button', { name: 'Entrar' }).click();
  await p.locator('app-tablero-de-inicio h1').waitFor(); // Inicio del diseño 2026-12
}

/** Las filas de la tabla, cada una como objeto por encabezado, con las etiquetas de sus botones. */
async function filas(p) {
  return p.locator('app-pcs ui-tabla').evaluate((t) => {
    const txt = (e) => (e?.innerText ?? '').replace(/\s+/g, ' ').trim();
    // Los encabezados se leen por su texto, no por `innerText`: el estilo los muestra en mayúsculas.
    const encabezados = [...t.querySelectorAll('[role=columnheader]')].map((h) =>
      (h.textContent ?? '').replace(/\s+/g, ' ').trim(),
    );
    return [...t.querySelectorAll('[role=row].fila:not(.encabezado)')].map((r) => {
      const celdas = [...r.querySelectorAll('[role=gridcell]')].map(txt);
      const f = Object.fromEntries(encabezados.map((e, i) => [e, celdas[i] ?? '']));
      f.botones = [...r.querySelectorAll('button')].map(
        (b) => b.getAttribute('aria-label') || txt(b),
      );
      return f;
    });
  });
}

const sinPropia = (n) => (n ?? '').replace(/ \(esta PC\)$/, '');
const deNombre = (fs, nombre, estado) =>
  fs.filter((f) => sinPropia(f.Nombre) === nombre && (!estado || f.Estado === estado));

/** Vuelve a leer las filas hasta que se cumpla `cond` (10 s); si no, falla diciendo qué esperaba. */
async function esperarFilas(p, cond, que) {
  let fs = [];
  for (let i = 0; i < 40; i++) {
    fs = await filas(p).catch(() => []);
    if (cond(fs)) return fs;
    await p.waitForTimeout(250);
  }
  throw new Error(
    `La lista de PCs no llegó a: ${que}. Filas: ${json(fs.map((f) => `${f.Nombre}/${f.Estado}`))}`,
  );
}

/** Elige una opción de un filtro y devuelve lo que pidió la pantalla, lo que respondió la API y lo que quedó en la tabla. */
async function filtrar(p, etiqueta, opcion) {
  const respuesta = p.waitForResponse(
    (r) => r.request().method() === 'GET' && /\/api\/v1\/syn\/dispositivos\?/.test(r.url()),
  );
  await p.getByRole('combobox', { name: etiqueta }).click();
  await p.getByRole('option', { name: opcion, exact: true }).click();
  const r = await respuesta;
  const api = await r.json();
  const total = api.total ?? api.datos.length;
  await p.locator('[data-resumen]', { hasText: `· ${total} PCs` }).waitFor({ timeout: 10000 });
  const nombresApi = api.datos.map((d) => d.nombre).sort();
  const nombres = (fs) => fs.map((f) => sinPropia(f.Nombre)).sort();
  // Se espera a que la tabla pinte lo que respondió la API; si nunca llega, se anota lo que quedó (lo juzga `pcs.mjs`).
  const fs = await esperarFilas(
    p,
    (x) => json(nombres(x)) === json(nombresApi),
    `${nombresApi.length} filas de la API`,
  ).catch(() => filas(p));
  const q = new URL(r.url()).searchParams;
  return {
    etiqueta,
    opcion,
    estado: q.get('estado'),
    tipo: q.get('tipo'),
    api: nombresApi,
    pantalla: nombres(fs),
    mostrado: limpio(await p.getByRole('combobox', { name: etiqueta }).innerText()),
  };
}

/** Abre la confirmación de una acción de la fila y devuelve el diálogo. */
async function confirmacion(p, boton, titulo, fila) {
  await (fila ?? p).getByRole('button', { name: boton, exact: true }).click();
  const d = p.getByRole('alertdialog', { name: titulo });
  await d.waitFor();
  return d;
}

async function aviso(p, texto) {
  await p.locator('[aria-live]').getByText(texto, { exact: true }).first().waitFor();
}

/** Lee el código del diálogo «Código de <nombre>», lo cierra con «Listo» y dice si quedó rastro en la página o el almacenamiento. */
async function leerCodigo(p, nombre, etiqueta, donde) {
  const d = p.getByRole('dialog', { name: `Código de ${nombre}` });
  await d.waitFor();
  const codigo = limpio(await d.locator('[data-codigo]').innerText());
  const textoAviso = limpio(await d.locator('ui-aviso').first().innerText());
  const vence = limpio(await d.locator('[data-vencimiento]').innerText());
  await foto(p, `pcs/${etiqueta}`);
  await d.getByRole('button', { name: 'Listo', exact: true }).click();
  await d.waitFor({ state: 'detached' });
  const rastro = await p.evaluate((c) => {
    const guardado = JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage });
    return { pagina: document.body.innerText.includes(c), almacenamiento: guardado.includes(c) };
  }, codigo);
  caso(`${etiqueta}: el código tiene 8 dígitos`, /^\d{8}$/.test(codigo), codigo.length);
  caso(
    `${etiqueta}: avisa que no se vuelve a mostrar y dónde se escribe`,
    textoAviso.includes('Este código no se vuelve a mostrar') && textoAviso.includes(donde),
    textoAviso,
  );
  caso(`${etiqueta}: muestra el vencimiento`, /^Vence el .+\.$/.test(vence), vence);
  caso(`${etiqueta}: al cerrar, el código ya no está en la página`, !rastro.pagina);
  caso(`${etiqueta}: el código no queda en localStorage ni sessionStorage`, !rastro.almacenamiento);
  return codigo;
}

export async function recorrer({ navegador, siembra: s }) {
  R = observado.datos = { casos: [], acciones: [], filtros: [] };
  const PC = s.nombres;
  const { ctx, p } = await abrir(navegador, 'admin-pcs');

  await paso('A. El navegador se activa como PC y entra con la prueba de posesión', async () => {
    await p.goto(base + '/');
    await p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
    await foto(p, 'pcs/activar');
    await p.getByRole('button', { name: 'Activar esta computadora' }).click();
    caso(
      'Activar sin código pide los 8 dígitos (sin llamar al servidor)',
      await aparece(p.getByText(FALTA_CODIGO)),
    );
    await p.getByLabel('Código de activación').fill(s.codigoPropia);
    await p.getByLabel('Nombre de esta computadora (opcional)').fill(PC.propia);
    await p.getByRole('button', { name: 'Activar esta computadora' }).click();
    await iniciarSesion(p, s.supervisor);
  });

  await paso('B. La lista de PCs: columnas y PC propia', async () => {
    const lista = p.waitForResponse(
      (r) => r.request().method() === 'GET' && /\/api\/v1\/syn\/dispositivos\?/.test(r.url()),
    );
    await irA(p, 'Administración', 'PCs');
    await p.getByRole('heading', { name: 'PCs', exact: true }).waitFor();
    const r = await lista;
    R.cabeceraDispositivo = r.request().headers()['x-dispositivo'] ?? null;
    await ver50(p);
    const fs = await esperarFilas(p, (x) => x.length >= 5, 'las 5 PCs sembradas');
    R.filasIniciales = fs;
    R.encabezados = await p
      .locator('app-pcs [role=columnheader]')
      .evaluateAll((hs) => hs.map((h) => (h.textContent ?? '').replace(/\s+/g, ' ').trim()));
    caso('Columnas de la lista', json(R.encabezados) === json(COLUMNAS), json(R.encabezados));
    const propia = deNombre(fs, PC.propia)[0];
    caso(
      'La PC del navegador se marca «(esta PC)»',
      propia?.Nombre === `${PC.propia} (esta PC)`,
      json(propia),
    );
    caso(
      'La PC propia está activa, por el método del navegador',
      propia?.Estado === 'Activa' && propia?.['Método'] === 'Navegador',
      json(propia),
    );
    caso(
      'La PC propia no ofrece Suspender ni Revocar',
      propia && !propia.botones.some((b) => /^(Suspender|Revocar) /.test(b)),
      json(propia?.botones),
    );
    const otra = deNombre(fs, PC.activa)[0];
    caso(
      'Otra PC activa sí ofrece Suspender y Revocar',
      otra?.botones.includes(`Suspender ${PC.activa}`) &&
        otra?.botones.includes(`Revocar ${PC.activa}`),
      json(otra?.botones),
    );
    caso(
      'La lista no muestra ningún código, solo «—» u «Hasta las …»',
      fs.every((f) => /^(—|Hasta las \d{2}:\d{2})$/.test(f['Código sin usar'])),
      json(fs.map((f) => f['Código sin usar'])),
    );
    await foto(p, 'pcs/lista');
  });

  await paso('C. Filtros de estado y tipo, de vuelta a «Todos»', async () => {
    for (const o of ['Pendientes', 'Activas', 'Suspendidas', 'Revocadas', 'Todos los estados'])
      R.filtros.push(await filtrar(p, 'Estado de la PC', o));
    for (const o of ['Caja', 'Mostrador', 'Todos los tipos'])
      R.filtros.push(await filtrar(p, 'Tipo de PC', o));
    // Dos filtros sin coincidencias: el estado vacío ofrece «Quitar filtros», que deja los dos en «Todos».
    R.filtros.push(await filtrar(p, 'Estado de la PC', 'Suspendidas'));
    R.filtros.push(await filtrar(p, 'Tipo de PC', 'Caja'));
    await p.getByText('Ninguna PC coincide').waitFor();
    await foto(p, 'pcs/sin-coincidencias');
    await p.getByRole('button', { name: 'Quitar filtros', exact: true }).click();
    const fs = await esperarFilas(
      p,
      (x) => x.length === R.filasIniciales.length,
      'la lista completa',
    );
    R.trasQuitarFiltros = {
      estado: limpio(await p.getByRole('combobox', { name: 'Estado de la PC' }).innerText()),
      tipo: limpio(await p.getByRole('combobox', { name: 'Tipo de PC' }).innerText()),
      pantalla: fs.map((f) => sinPropia(f.Nombre)).sort(),
    };
  });

  await paso('D. Registrar PC: faltantes, nombre repetido y alta (Alt N)', async () => {
    await p.getByRole('heading', { name: 'PCs', exact: true }).click();
    await p.keyboard.press('Alt+N');
    const d = p.getByRole('dialog', { name: 'Registrar PC' });
    R.atajoRegistrar = await aparece(d);
    caso('Alt N abre «Registrar PC»', R.atajoRegistrar);
    if (!R.atajoRegistrar) {
      await p.getByRole('button', { name: /^Registrar PC/ }).click();
      await d.waitFor();
    }
    await d.getByRole('button', { name: 'Registrar PC', exact: true }).click();
    caso(
      'Sin datos pide nombre y tipo',
      (await aparece(d.getByText('Escriba el nombre de la PC.'))) &&
        (await aparece(d.getByText('Elija el tipo de PC.'))),
    );
    await d.getByLabel('Nombre de la PC').fill(PC.pendiente);
    await d.getByRole('combobox', { name: 'Tipo de PC' }).click();
    await p.getByRole('option', { name: 'Mostrador', exact: true }).click();
    observado.esperadoConsola = /\b422\b/;
    await d.getByRole('button', { name: 'Registrar PC', exact: true }).click();
    await d.locator('[data-error]').waitFor();
    observado.esperadoConsola = null;
    const error = limpio(await d.locator('[data-error]').innerText());
    caso('Nombre repetido: lo dice el diálogo', error === NOMBRE_REPETIDO, error);
    await d.getByLabel('Nombre de la PC').fill(PC.nueva);
    await d.getByRole('button', { name: 'Registrar PC', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await aviso(p, `PC ${PC.nueva} registrada. Genere su código para activarla.`);
    const fs = await esperarFilas(
      p,
      (x) => deNombre(x, PC.nueva).length === 1,
      `«${PC.nueva}» en la lista`,
    );
    const nueva = deNombre(fs, PC.nueva)[0];
    caso(
      'La PC registrada queda pendiente, de tipo Mostrador',
      nueva.Estado === 'Pendiente de activar' && nueva.Tipo === 'Mostrador',
      json(nueva),
    );
  });

  await paso('E. Generar código: se ve una sola vez', async () => {
    await p.getByRole('button', { name: `Generar código de ${PC.nueva}`, exact: true }).click();
    R.codigoNueva = await leerCodigo(p, PC.nueva, 'codigo-nueva', 'autorizar-equipo'); // pendiente: se autoriza en Windows (IT-1064)
    // «Generar código» no vuelve a leer la lista; se lee pidiendo otra vez los pendientes y luego todos.
    await filtrar(p, 'Estado de la PC', 'Pendientes');
    await filtrar(p, 'Estado de la PC', 'Todos los estados');
    const fila = deNombre(await filas(p), PC.nueva)[0];
    caso(
      'La lista muestra solo la hora del código vigente',
      /^Hasta las \d{2}:\d{2}$/.test(fila?.['Código sin usar'] ?? ''),
      json(fila),
    );
    caso(
      'Con código vigente se ofrece «Anular código»',
      fila?.botones.includes(`Anular código de ${PC.nueva}`),
      json(fila?.botones),
    );
  });

  await paso('F. Anular código', async () => {
    const d = await confirmacion(p, `Anular código de ${PC.nueva}`, 'Anular código');
    caso(
      'Anular código explica que deja de servir',
      (await d.innerText()).includes('dejará de servir'),
      await d.innerText(),
    );
    await d.getByRole('button', { name: 'Anular código', exact: true }).click();
    await aviso(p, `Código de ${PC.nueva} anulado`);
    const fs = await esperarFilas(
      p,
      (x) => deNombre(x, PC.nueva)[0]?.['Código sin usar'] === '—',
      'el código anulado',
    );
    caso(
      'Anulado, ya no se ofrece «Anular código»',
      !deNombre(fs, PC.nueva)[0].botones.includes(`Anular código de ${PC.nueva}`),
    );
  });

  await paso('G. Suspender y reactivar la PC con caja', async () => {
    let d = await confirmacion(p, `Suspender ${PC.activa}`, 'Suspender PC');
    caso('Suspender nombra la PC', (await d.innerText()).includes(PC.activa));
    await d.getByRole('button', { name: 'Suspender', exact: true }).click();
    await aviso(p, `PC ${PC.activa} suspendida`);
    let fs = await esperarFilas(
      p,
      (x) => deNombre(x, PC.activa, 'Suspendida').length === 1,
      'la PC suspendida',
    );
    const sus = deNombre(fs, PC.activa)[0];
    caso('La suspendida muestra su ayuda', sus.Acciones.includes(AYUDA_SUSPENDIDA), sus.Acciones);
    caso(
      'La suspendida ofrece Reactivar y Revocar, no «Autorizar de nuevo», Suspender ni códigos',
      sus.botones.includes(`Reactivar ${PC.activa}`) &&
        sus.botones.includes(`Revocar ${PC.activa}`) &&
        !sus.botones.some((b) =>
          /^(Autorizar de nuevo|Suspender|Generar código|Anular código)/.test(b),
        ),
      json(sus.botones),
    );
    await foto(p, 'pcs/suspendida');
    d = await confirmacion(p, `Reactivar ${PC.activa}`, 'Reactivar PC');
    await d.getByRole('button', { name: 'Reactivar', exact: true }).click();
    await aviso(p, `PC ${PC.activa} reactivada`);
    fs = await esperarFilas(
      p,
      (x) => deNombre(x, PC.activa, 'Activa').length === 1,
      'la PC reactivada',
    );
  });

  await paso('H. Revocar pide el nombre; Cancelar no cambia nada', async () => {
    let d = await confirmacion(p, `Revocar ${PC.activa}`, 'Revocar PC');
    const texto = await d.innerText();
    caso(
      'Revocar avisa que cierra las sesiones',
      texto.includes('cierra las sesiones abiertas'),
      texto,
    );
    const revocar = d.getByRole('button', { name: 'Revocar', exact: true });
    const campo = d.getByLabel(`Escriba «${PC.activa}» para confirmar`);
    caso('Revocar empieza apagado', await revocar.isDisabled());
    await campo.fill(PC.activa.slice(0, -2));
    await p.waitForTimeout(300);
    caso('Con otro texto sigue apagado', await revocar.isDisabled());
    const antes = R.acciones.length;
    await d.getByRole('button', { name: 'Cancelar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await p.waitForTimeout(500);
    caso(
      'Cancelar no manda nada al servidor',
      R.acciones.length === antes,
      json(R.acciones.slice(antes)),
    );
    caso('Tras cancelar sigue activa', deNombre(await filas(p), PC.activa, 'Activa').length === 1);
    d = await confirmacion(p, `Revocar ${PC.activa}`, 'Revocar PC');
    await d.getByLabel(`Escriba «${PC.activa}» para confirmar`).fill(PC.activa);
    caso(
      'Con el nombre exacto se enciende',
      await aparece(d.locator('button[type=submit]:not([disabled])')),
    );
    await revocar.click();
    await aviso(p, `PC ${PC.activa} revocada`);
    const fs = await esperarFilas(
      p,
      (x) => deNombre(x, PC.activa, 'Revocada').length === 1,
      'la PC revocada',
    );
    const rev = deNombre(fs, PC.activa)[0];
    caso(
      'La revocada ofrece «Autorizar de nuevo» y ya no Editar, Suspender ni Revocar',
      rev.botones.includes(`Autorizar de nuevo ${PC.activa}`) &&
        !rev.botones.some((b) => /^(Editar|Suspender|Revocar) /.test(b)),
      json(rev.botones),
    );
  });

  await paso('I. Autorizar de nuevo la revocada', async () => {
    const d = await confirmacion(
      p,
      `Autorizar de nuevo ${PC.activa}`,
      `Autorizar de nuevo ${PC.activa}`,
    );
    const texto = await d.innerText();
    caso(
      'Autorizar de nuevo dice que conserva nombre, caja e historial',
      texto.includes('conserva nombre, caja e historial'),
      texto,
    );
    await d.getByRole('button', { name: 'Generar código', exact: true }).click();
    R.codigoDeNuevo = await leerCodigo(
      p,
      PC.activa,
      'codigo-de-nuevo',
      '«Activar esta computadora»',
    ); // activada por navegador
    const fs = await esperarFilas(
      p,
      (x) => /^Hasta las/.test(deNombre(x, PC.activa)[0]?.['Código sin usar'] ?? ''),
      'el código vigente de la revocada',
    );
    const rev = deNombre(fs, PC.activa)[0];
    caso(
      'Con el código generado sigue revocada (hasta que se use)',
      rev.Estado === 'Revocada',
      json(rev),
    );
    caso('Conserva su tipo', rev.Tipo === 'Caja', json(rev));
  });

  await paso('J. Autorizar de nuevo con el nombre ya tomado por otra PC', async () => {
    await p.getByRole('button', { name: /^Registrar PC/ }).click();
    const d = p.getByRole('dialog', { name: 'Registrar PC' });
    await d.waitFor();
    await d.getByLabel('Nombre de la PC').fill(PC.activa);
    await d.getByRole('combobox', { name: 'Tipo de PC' }).click();
    await p.getByRole('option', { name: 'Caja', exact: true }).click();
    await d.getByRole('button', { name: 'Registrar PC', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await aviso(p, `PC ${PC.activa} registrada. Genere su código para activarla.`);
    await esperarFilas(
      p,
      (x) => deNombre(x, PC.activa, 'Pendiente de activar').length === 1,
      'la otra PC con el mismo nombre',
    );
    observado.esperadoConsola = /\b422\b/;
    const c = await confirmacion(
      p,
      `Autorizar de nuevo ${PC.activa}`,
      `Autorizar de nuevo ${PC.activa}`,
    );
    await c.getByRole('button', { name: 'Generar código', exact: true }).click();
    await p.locator('[data-error-accion]').waitFor();
    observado.esperadoConsola = null;
    const error = limpio(await p.locator('[data-error-accion]').innerText());
    caso('Nombre tomado: lo explica y pide renombrar', error === AUTORIZAR_REPETIDO, error);
    caso(
      'Nombre tomado: no se abre ningún código',
      (await p.getByRole('dialog', { name: `Código de ${PC.activa}` }).count()) === 0,
    );
    await foto(p, 'pcs/nombre-tomado');
  });

  await paso('K. Historial de la PC', async () => {
    const fila = p
      .locator('[role=row].fila', { hasText: 'Revocada' })
      .filter({ hasText: PC.activa });
    await fila.getByRole('button', { name: `Historial de ${PC.activa}`, exact: true }).click();
    const d = p.getByRole('dialog', { name: `Historial de ${PC.activa}` });
    await d.locator('[data-registro], [data-vacio], [data-error]').first().waitFor();
    caso(
      'El historial dice su periodo',
      (await d.innerText()).includes('Movimientos de los últimos 31 días.'),
    );
    R.historial = (await d.locator('[data-registro]').allInnerTexts()).map(limpio);
    await foto(p, 'pcs/historial');
    await d.getByRole('button', { name: 'Cerrar', exact: true }).last().click();
    await d.waitFor({ state: 'detached' });
  });

  await paso('L. Sin permiso de bitácora no hay «Historial»', async () => {
    await p.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();
    await iniciarSesion(p, s.sinBitacora);
    await irA(p, 'Administración', 'PCs');
    const fs = await esperarFilas(p, (x) => x.length >= 5, 'la lista para quien no ve la bitácora');
    const botones = fs.flatMap((f) => f.botones);
    caso(
      'Sin `core.bitacora.consultar` no hay botón «Historial»',
      !botones.some((b) => b.startsWith('Historial de ')),
      json(botones),
    );
    caso(
      '…pero sí las demás acciones',
      botones.some((b) => b.startsWith('Editar ')),
      json(botones),
    );
    caso(
      'La misma PC sigue siendo «(esta PC)» con otra persona',
      deNombre(fs, PC.propia)[0]?.Nombre === `${PC.propia} (esta PC)`,
    );
    await foto(p, 'pcs/sin-bitacora');
    await ctx.close();
  });
}
