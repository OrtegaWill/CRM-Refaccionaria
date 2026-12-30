// Guion de inventarios (IT-1229). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Un almacenista (cuenta, solicita, envía y
// recibe) y un supervisor (autoriza) operan Existencias con clics y teclado; NUNCA `page.goto`. Después de cada paso se lee la API con el
// administrador (solo lectura): saldos de cada producto en A y B, sus movimientos y los documentos, en `observado.datos.pasos`. Las
// comprobaciones contra la cuenta propia las hace `inventarios.mjs`.
import { entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

/** Lectura de la API con el administrador (solo lectura). Renueva su sesión cada 10 minutos: el token vive 15. */
function lector(s) {
  let token = null;
  let desde = 0;
  const cabeceras = (extra = {}) => ({
    'Content-Type': 'application/json',
    'X-Dispositivo': s.tokenTerminal,
    ...extra,
  });
  return async (ruta) => {
    if (!token || Date.now() - desde > 10 * 60_000) {
      const r = await fetch(s.api + '/core/sesiones', {
        method: 'POST',
        headers: cabeceras({ 'Idempotency-Key': crypto.randomUUID() }),
        body: JSON.stringify({ nombreAcceso: s.admin.acceso, contrasena: s.admin.contrasena }),
      });
      token = (await r.json()).tokens.tokenAcceso;
      desde = Date.now();
    }
    const r = await fetch(s.api + ruta, {
      headers: cabeceras({ Authorization: `Bearer ${token}` }),
    });
    if (r.status !== 200) throw new Error(`GET ${ruta} -> ${r.status}`);
    return r.json();
  };
}

const n = (x) => (x === null || x === undefined ? null : Number(x));

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p
    .getByRole('option', { name: opcion, exact: typeof opcion === 'string' })
    .first()
    .click();
}

/** Busca el producto por código en `app-selector-concepto` y lo elige. */
async function elegirProducto(zona, p, codigo) {
  const caja = zona.getByPlaceholder('Código, código de barras o nombre');
  await caja.fill(codigo);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/cat/conceptos') && r.request().method() === 'GET'),
    caja.press('Enter'),
  ]);
  await elegirEn(zona, p, 'Producto', new RegExp(codigo));
}

/** La próxima respuesta a una ruta (`patron` sobre la dirección) con ese método. */
const respuesta = (p, patron, metodo = 'POST') =>
  p.waitForResponse((r) => patron.test(r.url()) && r.request().method() === metodo);
const cuerpo = async (r) => {
  try {
    return await r.json();
  } catch {
    return null;
  }
};

/** Una fila de `ui-tabla` como objeto { encabezado: texto }. */
async function filaComoObjeto(tabla, fila) {
  // textContent y no innerText: la tabla pone los encabezados en mayúsculas con CSS y innerText los devuelve así.
  const encabezados = await tabla.locator('[role=columnheader]').allTextContents();
  const celdas = await fila.locator('[role=gridcell]').allTextContents();
  return Object.fromEntries(encabezados.map((e, i) => [limpio(e), limpio(celdas[i] ?? '')]));
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { pasos: [], kardex: {} });
  const leer = lector(s);
  const { A, B } = s.almacenes;
  const { P1, P2 } = s.productos;
  const K = s.cuenta;

  /** Lo que la API dice ahora: saldos y movimientos de P1 y P2 en A y B, y los documentos del guion. */
  async function api(nombre, extra = {}) {
    const saldos = {};
    const movimientos = {};
    for (const [kp, prod] of Object.entries({ P1, P2 }))
      for (const [ka, alm] of Object.entries({ A, B })) {
        const f = (await leer(`/inv/saldos?conceptoId=${prod.id}&almacenId=${alm.id}`)).datos?.[0];
        saldos[`${kp}.${ka}`] = {
          existencia: n(f?.existencia ?? 0),
          disponible: n(f?.disponible ?? 0),
          enTransito: n(f?.enTransito ?? 0),
        };
        const m = await leer(
          `/inv/movimientos?conceptoId=${prod.id}&almacenId=${alm.id}&pagina=1&tamano=200`,
        );
        movimientos[`${kp}.${ka}`] = (m.datos ?? []).map((x) => ({
          id: x.id,
          tipo: x.tipo,
          sentido: n(x.sentido),
          cantidad: n(x.cantidad),
          existenciaResultante: n(x.existenciaResultante),
          origenTipo: x.origen?.tipo ?? null,
          origenId: x.origen?.id ?? null,
          compensaAId: x.compensaAId ?? null,
          compensadoPorId: x.compensadoPorId ?? null,
        }));
      }
    const documentos = {};
    if (R.conteo?.id) {
      const c = await leer(`/inv/conteos/${R.conteo.id}?pagina=1&tamano=50`);
      documentos.conteo = { estado: c.estado, ajusteId: c.ajusteId ?? null, version: c.version };
    }
    if (R.traspaso?.id) {
      const t = await leer(`/inv/traspasos/${R.traspaso.id}`);
      documentos.traspaso = {
        estado: t.estado,
        version: t.version,
        lineas: (t.lineas ?? []).map((l) => ({
          enviada: n(l.cantidadEnviada),
          recibida: n(l.cantidadRecibida),
          danada: n(l.cantidadDanada),
        })),
      };
    }
    const x = { paso: nombre, saldos, movimientos, documentos, ...extra };
    if (extra.conResurtido) {
      delete x.conResurtido;
      const r = await leer(`/inv/resurtido?almacenId=${B.id}&pagina=1&tamano=200`);
      const f = (r.datos ?? []).find((y) => y.conceptoId === P1.id);
      x.resurtido = f
        ? {
            cantidadSugerida: n(f.cantidadSugerida),
            disponible: n(f.disponible),
            enTransito: n(f.enTransito),
            maximo: n(f.maximo),
          }
        : null;
    }
    R.pasos.push(x);
  }

  const almacen = await entrar(navegador, 'almacenista', s.almacenista);
  const supervisor = await entrar(navegador, 'supervisor', s.supervisor);
  const a = almacen.p;
  const sp = supervisor.p;
  await api('inicio');

  /** El supervisor abre Resurtido, filtra el almacén B y lee la fila de P1. */
  async function resurtidoEnPantalla() {
    await irA(sp, 'Existencias', 'Resurtido');
    const lista = sp.locator('app-resurtido');
    await lista.getByRole('heading', { name: 'Resurtido', level: 2 }).waitFor();
    await Promise.all([
      respuesta(sp, new RegExp(`/inv/resurtido\\?.*almacenId=${B.id}`), 'GET'),
      elegirEn(lista, sp, 'Almacén', B.etiqueta),
    ]);
    const fila = lista.locator('[role=row].fila:not(.encabezado)', { hasText: P1.codigo });
    await fila.first().waitFor();
    return filaComoObjeto(lista.locator('[role=grid]'), fila.first());
  }

  /** Abre la ficha de un traspaso desde la lista (siempre se lee del servidor al abrir). */
  async function abrirTraspaso(p) {
    await irA(p, 'Existencias', 'Traspasos');
    await p.getByRole('button', { name: `Ver traspaso ${R.traspaso.folio}` }).click();
    const d = p.locator('app-traspaso-detalle');
    await d.locator('[data-datos]').waitFor();
    return d;
  }
  const cerrarTraspaso = async (d) => {
    await d.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
  };

  await paso('A1. El almacenista abre un conteo completo de A y captura a ciegas', async () => {
    await irA(a, 'Existencias', 'Conteos');
    await a.locator('[data-nuevo]').click();
    const f = a.locator('app-conteo-nuevo');
    await f.waitFor();
    await elegirEn(f, a, 'Almacén', A.etiqueta);
    const lectura = respuesta(a, /\/inv\/conteos\/[0-9a-f-]{36}(\?|$)/, 'GET');
    const [alta] = await Promise.all([
      respuesta(a, /\/inv\/conteos$/),
      f.getByRole('button', { name: 'Abrir conteo', exact: true }).click(),
    ]);
    const conteo = await cuerpo(alta);
    R.conteo = { id: conteo?.id, folio: conteo?.folio, estadoAlta: alta.status() };
    const ficha = a.locator('app-conteo-detalle');
    await ficha.locator('[data-ciego]').waitFor();
    const leida = await cuerpo(await lectura);
    const tabla = ficha.locator('table[data-lineas]');
    await tabla.waitFor();
    R.ciego = {
      aviso: limpio(await ficha.locator('[data-ciego]').innerText()),
      encabezados: (await tabla.locator('thead th').allInnerTexts()).map(limpio),
      contados: (await tabla.locator('[data-contado]').allInnerTexts()).map(limpio),
      apiConExistencia: (leida?.lineas ?? []).some(
        (l) => 'existenciaFoto' in l || 'movimientosDurante' in l || 'diferencia' in l,
      ),
    };
    await foto(a, 'INV1-conteo-ciego');
    const captura = ficha.locator('[data-captura]');
    for (const [k, prod] of [
      ['P1', P1],
      ['P2', P2],
    ]) {
      await captura.getByLabel('Cantidad contada (opcional)').fill(String(K.contado[k]));
      const codigo = captura.getByLabel('Código de barras o código del producto');
      await codigo.fill(prod.codigo);
      await codigo.press('Enter');
      await ficha.locator('[data-pendiente]', { hasText: prod.codigo }).waitFor();
    }
    await ficha.locator('[data-leyendo]').waitFor({ state: 'detached' });
    R.ciego.encabezadosTrasCapturar = (await tabla.locator('thead th').allInnerTexts()).map(limpio);
    await foto(a, 'INV2-captura-por-guardar');
    await Promise.all([respuesta(a, /\/capturar$/), ficha.locator('[data-guardar]').click()]);
    await ficha.locator('[data-pendientes]').waitFor({ state: 'detached' });
  });

  await paso('A2. Cierra el conteo: P1 queda con −1', async () => {
    const ficha = a.locator('app-conteo-detalle');
    await ficha.locator('[data-cerrar]').click();
    await Promise.all([
      respuesta(a, /\/cerrar$/),
      a.locator('app-confirmacion').getByRole('button', { name: 'Cerrar conteo' }).click(),
    ]);
    await ficha.locator('[data-diferencia]').first().waitFor();
    R.diferencias = {};
    for (const [k, prod] of [
      ['P1', P1],
      ['P2', P2],
    ])
      R.diferencias[k] = limpio(
        await ficha
          .locator('tr[data-linea]', { hasText: prod.codigo })
          .locator('[data-diferencia]')
          .innerText(),
      );
    await foto(a, 'INV3-conteo-cerrado');
    await api('a-cerrado');
  });

  await paso('A3. Quien contó intenta autorizar su conteo y el servidor lo rechaza', async () => {
    const ficha = a.locator('app-conteo-detalle');
    await ficha.locator('[data-autorizar]').click();
    const m = a.locator('app-motivo');
    await m.waitFor();
    observado.esperadoConsola = /\b422\b/;
    const [r] = await Promise.all([
      respuesta(a, /\/inv\/conteos\/[^/]+\/autorizar$/),
      m.getByRole('button', { name: 'Autorizar diferencias' }).click(),
    ]);
    const c = await cuerpo(r);
    await ficha.locator('[data-error-accion]').waitFor();
    R.rechazoConteo = {
      estado: r.status(),
      codigo: c?.codigo ?? null,
      mensaje: c?.mensaje ?? null,
      pantalla: limpio(await ficha.locator('[data-error-accion]').innerText()),
    };
    observado.esperadoConsola = null;
    await foto(a, 'INV4-quien-conto-no-autoriza');
    await api('a-rechazo');
  });

  await paso('A4. El supervisor autoriza y nace el ajuste con folio', async () => {
    await irA(sp, 'Existencias', 'Conteos');
    await sp.getByRole('button', { name: `Abrir conteo ${R.conteo.folio}` }).click();
    const ficha = sp.locator('app-conteo-detalle');
    await ficha.locator('[data-autorizar]').waitFor();
    await ficha.locator('[data-autorizar]').click();
    const m = sp.locator('app-motivo');
    await m.waitFor();
    await m.getByLabel('Motivo').fill('Faltante confirmado en la revisión');
    const [r] = await Promise.all([
      respuesta(sp, /\/inv\/conteos\/[^/]+\/autorizar$/),
      m.getByRole('button', { name: 'Autorizar diferencias' }).click(),
    ]);
    R.autorizaConteo = { estado: r.status(), ajuste: (await cuerpo(r))?.ajuste ?? null };
    await ficha.locator('[data-ajuste]').waitFor();
    R.ajusteEnPantalla = limpio(await ficha.locator('[data-ajuste]').innerText());
    await foto(sp, 'INV5-ajuste-del-conteo');
    await api('a-autorizado');
  });

  await paso('B1. El almacenista solicita un ajuste de +2 con motivo', async () => {
    await irA(a, 'Existencias', 'Ajustes y mermas');
    await a.locator('app-ajustes [data-nuevo]').click();
    const f = a.locator('app-ajuste-formulario');
    await f.waitFor();
    await elegirEn(f, a, 'Almacén', A.etiqueta);
    await elegirEn(f, a, 'Motivo', s.motivo.descripcion);
    await elegirProducto(f, a, P1.codigo);
    await elegirEn(f, a, 'Sentido', 'Entrada');
    await f.getByLabel('Cantidad', { exact: true }).fill(String(K.ajuste));
    await f.locator('[data-agregar-linea]').click();
    await f.locator('[data-linea]').waitFor();
    await foto(a, 'INV6-ajuste-manual');
    const [r] = await Promise.all([
      respuesta(a, /\/inv\/ajustes$/),
      f.getByRole('button', { name: 'Solicitar ajuste' }).click(),
    ]);
    const c = await cuerpo(r);
    R.ajusteManual = { id: c?.id, folio: c?.folio, estadoAlta: r.status() };
    await f.waitFor({ state: 'detached' });
    await api('b-solicitado');
  });

  await paso('B2. El supervisor autoriza el ajuste manual', async () => {
    await irA(sp, 'Existencias', 'Ajustes y mermas');
    await sp.getByRole('button', { name: `Ver ajuste ${R.ajusteManual.folio}` }).click();
    const d = sp.locator('app-ajuste-detalle');
    await d.locator('[data-autorizar]').click();
    const m = sp.locator('app-motivo');
    await m.waitFor();
    await Promise.all([
      respuesta(sp, /\/inv\/ajustes\/[^/]+\/autorizar$/),
      m.getByRole('button', { name: 'Autorizar ajuste' }).click(),
    ]);
    await d.waitFor({ state: 'detached' });
    await api('b-autorizado');
  });

  await paso(
    'C1. El almacenista solicita un traspaso de 3 de A a B; el supervisor lo autoriza',
    async () => {
      await irA(a, 'Existencias', 'Traspasos');
      await a.locator('app-traspasos [data-nuevo]').click();
      const f = a.locator('app-traspaso-formulario');
      await f.waitFor();
      await elegirEn(f, a, 'Almacén de origen', A.etiqueta);
      await elegirEn(f, a, 'Almacén de destino', B.etiqueta);
      await elegirProducto(f, a, P1.codigo);
      await f.getByLabel('Cantidad', { exact: true }).fill(String(K.traspaso));
      await f.locator('[data-agregar-linea]').click();
      await f.locator('[data-linea]').waitFor();
      const [r] = await Promise.all([
        respuesta(a, /\/inv\/traspasos$/),
        f.getByRole('button', { name: 'Solicitar traspaso' }).click(),
      ]);
      const c = await cuerpo(r);
      R.traspaso = { id: c?.id, folio: c?.folio, estadoAlta: r.status() };
      await f.waitFor({ state: 'detached' });
      const d = await abrirTraspaso(sp);
      await Promise.all([
        respuesta(sp, /\/inv\/traspasos\/[^/]+\/autorizar$/),
        d.locator('[data-autorizar]').click(),
      ]);
      await d.getByText('Autorizado', { exact: true }).waitFor();
      await cerrarTraspaso(d);
      await api('c-autorizado');
    },
  );

  await paso('C2. El almacenista envía: baja A y queda en tránsito en B', async () => {
    const d = await abrirTraspaso(a);
    await d.locator('[data-enviar]').click();
    await Promise.all([
      respuesta(a, /\/inv\/traspasos\/[^/]+\/enviar$/),
      d.locator('[data-confirmar-envio]').click(),
    ]);
    await d.locator('[data-recibir]').waitFor();
    await foto(a, 'INV7-traspaso-enviado');
    await cerrarTraspaso(d);
    const pantalla = await resurtidoEnPantalla();
    await foto(sp, 'INV8-resurtido-con-transito');
    await api('c-enviado', { conResurtido: true, resurtidoPantalla: pantalla });
  });

  const nombreRecibida = `Cantidad recibida ahora de ${P1.nombre}`;
  await paso('C3. Recibe 2', async () => {
    const d = await abrirTraspaso(a);
    await d.locator('[data-recibir]').click();
    await d.getByLabel(nombreRecibida).fill(String(K.recibe[0]));
    await Promise.all([
      respuesta(a, /\/inv\/traspasos\/[^/]+\/recibir$/),
      d.locator('[data-confirmar-recepcion]').click(),
    ]);
    await d.locator('[data-recibir]').waitFor();
    await api('c-recibido-2');
  });

  await paso(
    'C4. Una recepción de más: el servidor responde 422 y la pantalla lo enseña',
    async () => {
      const d = a.locator('app-traspaso-detalle');
      await d.locator('[data-recibir]').click();
      // La pantalla misma no deja pedir más de lo que falta: lo dice y no envía nada.
      let envios = 0;
      const contar = (q) => {
        if (/\/inv\/traspasos\/[^/]+\/recibir$/.test(q.url()) && q.method() === 'POST') envios++;
      };
      a.on('request', contar);
      await d.getByLabel(nombreRecibida).fill(String(K.deMas));
      await d.locator('[data-confirmar-recepcion]').click();
      await d.locator('[data-error-modo]').waitFor();
      await a.waitForTimeout(500);
      a.off('request', contar);
      R.deMasLocal = { envios, texto: limpio(await d.locator('[data-error-modo]').innerText()) };
      // Lo que llegaría de otra terminal: falta 1, se escribe 1 y lo que viaja pide más (la petición se reescribe en el camino).
      const patron = '**/api/v1/inv/traspasos/*/recibir';
      let pedido = null;
      await almacen.ctx.route(patron, (route) => {
        const c = JSON.parse(route.request().postData() ?? '{}');
        for (const l of c.lineas ?? []) l.cantidadRecibida = K.deMas;
        pedido = c.lineas?.[0]?.cantidadRecibida ?? null;
        return route.continue({ postData: JSON.stringify(c) });
      });
      observado.esperadoConsola = /\b422\b/;
      await d.getByLabel(nombreRecibida).fill(String(K.recibe[1]));
      const [r] = await Promise.all([
        respuesta(a, /\/inv\/traspasos\/[^/]+\/recibir$/),
        d.locator('[data-confirmar-recepcion]').click(),
      ]);
      const c = await cuerpo(r);
      await d.locator('[data-error]').waitFor();
      await almacen.ctx.unroute(patron);
      R.deMasServidor = {
        estado: r.status(),
        codigo: c?.codigo ?? null,
        mensaje: c?.mensaje ?? null,
        pedido,
        pantalla: limpio(await d.locator('[data-error]').innerText()),
      };
      observado.esperadoConsola = null;
      await foto(a, 'INV9-recibir-de-mas');
      await api('c-de-mas');
    },
  );

  await paso('C5. Recibe 1: recibido acumulado = enviado', async () => {
    const d = a.locator('app-traspaso-detalle');
    await Promise.all([
      respuesta(a, /\/inv\/traspasos\/[^/]+\/recibir$/),
      d.locator('[data-confirmar-recepcion]').click(),
    ]);
    await d.locator('[data-confirmar-recepcion]').waitFor({ state: 'detached' });
    await cerrarTraspaso(d);
    await api('c-recibido-1');
  });

  await paso('D. Resurtido de P1 en B: máximo − disponible − en tránsito', async () => {
    const pantalla = await resurtidoEnPantalla();
    await foto(sp, 'INV10-resurtido');
    await api('d-resurtido', { conResurtido: true, resurtidoPantalla: pantalla });
  });

  await paso('E. Kardex de P1 en A y en B', async () => {
    // La primera pestaña de Existencias es la lista (como en «tienda»); el riel parte «Existencias» con guion blando.
    await irA(sp, 'Existencias');
    const lista = sp.locator('app-existencias');
    for (const [ka, alm] of [
      ['A', A],
      ['B', B],
    ]) {
      await Promise.all([
        respuesta(sp, new RegExp(`/inv/saldos\\?.*almacenId=${alm.id}`), 'GET'),
        elegirEn(lista, sp, 'Almacén', alm.etiqueta),
      ]);
      await lista.getByRole('button', { name: `Kardex de ${P1.nombre}` }).click();
      const k = sp.locator('app-kardex');
      await k.locator('[data-kardex], [data-vacio]').first().waitFor();
      const filas = k.locator('tr[data-movimiento]');
      R.kardex[ka] = [];
      for (let i = 0; i < (await filas.count()); i++) {
        const fila = filas.nth(i);
        const celdas = (await fila.locator('td').allInnerTexts()).map(limpio);
        R.kardex[ka].push({
          origen: limpio(await fila.locator('code').innerText()),
          existencia: celdas[celdas.length - 3],
          compensa: (await fila.locator('[data-compensa], [data-compensado]').count()) > 0,
          celdas,
        });
      }
      await foto(sp, `INV11-kardex-${ka}`);
      await k.getByRole('button', { name: 'Cerrar', exact: true }).click();
      await k.waitFor({ state: 'detached' });
    }
    await api('e-kardex');
  });
}
