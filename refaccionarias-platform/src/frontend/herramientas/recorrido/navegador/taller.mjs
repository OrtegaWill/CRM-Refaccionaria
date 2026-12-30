// Guion de taller (IT-771; PI-TAL-01 y CP-TAL-54). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Cuatro personas con los roles de origen
// del servidor (asesor, jefe de taller, mecánico, almacenista) y la caja del cajero sembrado. Todo se opera con clics y teclado sobre elementos nativos;
// NUNCA `page.goto`. Lo que cada paso debe dejar en inventario y en la orden se lee de la API con el administrador (solo lectura) y se guarda en
// `observado.datos.pasos`; las comprobaciones contra el cálculo propio y la base las hace `taller.mjs`.
// Fase «tableta» (CP-TAL-54): recepción, diagnóstico y actividades se hacen en una tableta de 768 × 1024 con pantalla táctil; también calidad y
// entrega de la primera orden y el surtido de la segunda (IT-1204).
// Fase «teléfono» (IT-1204, FR-TAL-048): una segunda orden, en otra unidad, se recibe, diagnostica, trabaja, revisa y entrega en un teléfono de
// 390 × 844 con pantalla táctil; lo que el teléfono deja de lectura (presupuesto, autorización, asignación, cierre) se hace en la PC.
import { entrar, foto, irA, limpio, observado, paso, sinDesbordeHorizontal } from './lib.mjs';

// Un PNG válido de 1 × 1 (inventado): lo que sube el campo de fotografía y de evidencia.
const PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
  'base64',
);
const archivoPng = (nombre) => ({ name: nombre, mimeType: 'image/png', buffer: PNG });

/** Un navegador que abre sus contextos como una tableta: 768 × 1024 y pantalla táctil. `entrar` solo usa `newContext`. */
const comoTableta = (b) => ({
  newContext: (o) => b.newContext({ ...o, viewport: { width: 768, height: 1024 }, hasTouch: true }),
});

/** Como `comoTableta`, pero un teléfono: 390 × 844, pantalla táctil y ventana de móvil (respeta la etiqueta `viewport`). */
const comoTelefono = (b) => ({
  newContext: (o) =>
    b.newContext({ ...o, viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true }),
});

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
        body: JSON.stringify({
          nombreAcceso: s.acceso.admin.acceso,
          contrasena: s.acceso.admin.contrasena,
        }),
      });
      token = (await r.json()).tokens.tokenAcceso;
      desde = Date.now();
    }
    const r = await fetch(s.api + ruta, {
      headers: cabeceras({ Authorization: `Bearer ${token}` }),
    });
    return r.json();
  };
}

/** Las acciones que mide la tableta desde IT-771 (pantallas de recepción, diagnóstico y actividades; «Pausar», IT-1204). */
const ACCIONES = [
  '[data-siguiente]',
  '[data-anterior]',
  '[data-abrir]',
  '[data-terminar]',
  '[data-comenzar]',
  '[data-pausar]',
  '[data-agregar-hallazgo]',
  '[data-guardar-hallazgo]',
  '[data-agregar-pertenencia]',
  '[data-aceptar]',
  '[data-guardar]',
];
/**
 * IT-1204: en el teléfono y en las pantallas nuevas de la tableta (calidad, entrega y surtido) se miden además las acciones de la ficha que
 * quedan a la vista, calidad, entregar, la firma con el dedo y los botones de las tarjetas.
 */
const ACCIONES_TACTILES = [
  ...ACCIONES,
  '[data-cancelar-panel]',
  '[data-accion]',
  '[data-pasa]',
  '[data-regresar]',
  '[data-cerrar-calidad]',
  '[data-entregar]',
  '[data-elegir]',
  '[data-cerrar-entrega]',
  '[data-abrir-firma]',
  '[data-borrar-firma]',
  '[data-cancelar-firma]',
  '[data-guardar-firma]',
  '[data-elegir-cliente]',
  '[data-quitar-pertenencia]',
  '[data-ver-fotos]',
];

/**
 * Lo que se ve de la pantalla: ventana, pantalla táctil y puntero grueso, desplazamiento horizontal, tamaño y tipo de cada botón de
 * acción visible, y lo marcado solo para escritorio que se ve (en el teléfono no debe verse nada: `ficha.css`).
 */
async function tomarMedidas(p, selectores) {
  await p.waitForTimeout(400);
  return p.evaluate((sel) => {
    const visible = (e) => {
      const r = e.getBoundingClientRect();
      const c = getComputedStyle(e);
      return r.width > 0 && r.height > 0 && c.visibility !== 'hidden' && c.display !== 'none';
    };
    const nombre = (e) => (e.getAttribute('aria-label') || e.textContent || '').trim().slice(0, 40);
    const acciones = [...document.querySelectorAll(sel)].filter(visible);
    return {
      ventana: { width: innerWidth, height: innerHeight },
      tactil: navigator.maxTouchPoints > 0,
      punteroGrueso: matchMedia('(pointer: coarse)').matches,
      scrollWidth: document.documentElement.scrollWidth,
      clientWidth: document.documentElement.clientWidth,
      botones: acciones.map((e) => {
        const r = e.getBoundingClientRect();
        return {
          nombre: nombre(e),
          etiqueta: e.tagName,
          ancho: Math.round(r.width),
          alto: Math.round(r.height),
        };
      }),
      soloEscritorio: [
        ...document.querySelectorAll(
          '.solo-escritorio, .acciones-ficha button:not(.tambien-telefono)',
        ),
      ]
        .filter(visible)
        .map((e) => `${e.tagName.toLowerCase()} ${nombre(e)}`),
    };
  }, selectores.join(','));
}

/** Mide la pantalla de una tableta: ventana, desplazamiento horizontal, tamaño y tipo de cada botón de acción y el campo de fotografía. */
async function medir(p, fase, donde, selectores = ACCIONES) {
  const m = await tomarMedidas(p, selectores);
  delete m.soloEscritorio; // en la tableta lo de escritorio sí se ve
  (observado.datos.tableta ??= []).push({ fase, donde, ...m });
  // IT-1122: la misma pantalla, sin botones tapados ni fuera de la ventana en la tableta (AC-1122-1) y a 1280 × 720 (AC-1122-2).
  await sinDesbordeHorizontal(p, `768×1024 ${donde}`);
  const antes = p.viewportSize();
  await p.setViewportSize({ width: 1280, height: 720 });
  await sinDesbordeHorizontal(p, `1280×720 ${donde}`);
  await p.setViewportSize(antes);
}

/**
 * IT-1204 (AC-1204-2): mide la pantalla del teléfono con las mismas reglas que la tableta, guarda el tamaño con el que se abrió el contexto
 * (M2: una fase de teléfono abierta a otro ancho no pasa) y revisa botones tapados o fuera de la ventana con las comprobaciones de IT-1122.
 */
async function medirTelefono(p, fase, donde) {
  const m = await tomarMedidas(p, ACCIONES_TACTILES);
  (observado.datos.telefono ??= []).push({ fase, donde, configurada: p.viewportSize(), ...m });
  await sinDesbordeHorizontal(p, `390×844 ${donde}`);
}

/** La pantalla de la orden desde la lista: busca por folio y abre con doble clic en la fila (o Enter). */
async function abrirOrden(p, folio) {
  await irA(p, 'Taller', 'Órdenes');
  await p.getByLabel('Buscar orden').fill(folio);
  await p.waitForTimeout(900);
  const fila = p.getByRole('row').filter({ hasText: folio }).first();
  await fila.waitFor();
  await fila.dblclick();
  await p.getByRole('heading', { name: `Orden ${folio}` }).waitFor();
}

const pestana = async (p, nombre) => {
  await p.getByRole('tab', { name: nombre }).click();
};

/** Un selector con búsqueda propio de la biblioteca (combobox con su etiqueta). */
async function elegirEnSelector(p, etiqueta, opcion) {
  await p.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion }).first().click();
}

/** El panel de asignación de la ficha: papel, técnico y bahía (los únicos que hay) y guardar. */
async function asignar(p, papel) {
  await p.locator('[data-accion="asignar"]').click();
  const f = p.locator('[data-formulario-asignacion]');
  await f.waitFor();
  await f.locator('[data-papel]').selectOption(papel);
  await f.locator('[data-tecnico]').selectOption({ index: 1 });
  await f.locator('[data-bahia]').selectOption({ index: 1 });
  await f.locator('[data-guardar]').click();
  await p.locator('[data-asignacion] [data-hecho]').waitFor();
}

/** Una línea del presupuesto: tipo, búsqueda por código, cantidad y, si se da, descripción. */
async function agregarLinea(p, tipo, codigo, cantidad, descripcion) {
  await p.locator('[data-agregar-linea]').click();
  await p.locator('[data-formulario-linea]').waitFor();
  await p.getByRole('radio', { name: tipo, exact: true }).click();
  await p.locator('[data-buscar]').fill(codigo);
  await p.locator('[data-buscar]').press('Enter');
  await p.locator('[data-resultado]').first().click();
  if (descripcion) await p.getByLabel('Descripción').fill(descripcion);
  await p.getByLabel('Cantidad', { exact: true }).fill(String(cantidad));
  await p.locator('[data-guardar-linea]').click();
  await p.locator('[data-formulario-linea]').waitFor({ state: 'detached' });
}

/** La autorización del cliente por teléfono de todo lo presentado (la evidencia es la nota de lo conversado). */
async function autorizarPorTelefono(p, fotos = []) {
  await p.locator('[data-autorizar]').click();
  await p.locator('[data-autorizacion]').waitFor();
  const todas = p.locator('[data-autorizacion] [data-autoriza]');
  for (let i = 0; i < (await todas.count()); i++) await todas.nth(i).check();
  await p.getByLabel('Nombre de quien autoriza').fill('Persona Ficticia Cliente');
  await p.getByRole('radio', { name: 'Teléfono' }).click();
  // Por teléfono la evidencia es la nota de lo conversado (obligatoria).
  await p
    .locator('[data-autorizacion] [data-observaciones]')
    .fill('El cliente autorizó todo por teléfono');
  await p.locator('[data-total]:not(:has-text("Calculando"))').first().waitFor();
  if (fotos[0]) await foto(p, fotos[0]);
  await p.locator('[data-registrar]').click();
  await p.locator('[data-resultado]').waitFor();
  if (fotos[1]) await foto(p, fotos[1]);
  await p.locator('[data-resultado] [data-cerrar]').click();
}

/** El jefe asigna responsable y bahía, crea la actividad de la mano de obra y pide todas las refacciones al almacén. */
async function prepararTrabajo(p, folio, fotoActividad) {
  await abrirOrden(p, folio);
  await asignar(p, 'responsable');
  await p.locator('[data-propuesta]').first().waitFor();
  await p.locator('[data-tecnico-actividad]').first().selectOption({ index: 1 });
  await p.locator('[data-estimado]').first().fill('30');
  await p.locator('[data-crear-actividad]').first().click();
  await p.locator('[data-actividad]').first().waitFor();
  if (fotoActividad) await foto(p, fotoActividad);
  await p.locator('[data-cerrar-asignacion]').click();

  await pestana(p, 'Trabajo');
  await p.locator('[data-solicitar-todo]').click();
  await p.locator('[data-refacciones] [data-hecho]').waitFor();
}

/** Pixeles con tinta en el lienzo de la firma: más de cero es que el trazo quedó dibujado. */
const tinta = (lienzo) =>
  lienzo.evaluate((c) => {
    const d = c.getContext('2d')?.getImageData(0, 0, c.width, c.height).data ?? [];
    let n = 0;
    for (let i = 3; i < d.length; i += 4) if (d[i]) n++;
    return n;
  });

/**
 * Firma con el dedo (SPEC-TAL-001 §6.1 punto 6, FR-TAL-048): un trazo de toques del protocolo del navegador (`touchStart`, `touchMove`,
 * `touchEnd`), que el lienzo recibe como eventos de puntero de tipo táctil. Si el navegador no los convirtiera, se traza con el ratón y se
 * anota: lo que se comprueba es que el lienzo quedó con tinta, y el reporte dice por qué vía.
 */
async function firmarConElDedo(p) {
  const lienzo = p.locator('app-taller-firma [data-lienzo]');
  await lienzo.waitFor();
  await p.waitForTimeout(400); // el lienzo toma su tamaño después de dibujarse (y al tomarlo se borra)
  const c = await lienzo.boundingBox();
  const punto = ([fx, fy]) => ({ x: c.x + c.width * fx, y: c.y + c.height * fy, id: 1 });
  const trazo = [
    [0.15, 0.6],
    [0.3, 0.4],
    [0.45, 0.6],
    [0.6, 0.4],
    [0.75, 0.6],
    [0.85, 0.45],
  ];
  const cdp = await p.context().newCDPSession(p);
  await cdp.send('Input.dispatchTouchEvent', {
    type: 'touchStart',
    touchPoints: [punto(trazo[0])],
  });
  for (const q of trazo.slice(1))
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [punto(q)] });
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await cdp.detach();
  let pixeles = await tinta(lienzo);
  if (pixeles > 0) return { via: 'dedo', pixeles };
  const [x0, y0] = [punto(trazo[0]).x, punto(trazo[0]).y];
  await p.mouse.move(x0, y0);
  await p.mouse.down();
  for (const q of trazo.slice(1)) await p.mouse.move(punto(q).x, punto(q).y, { steps: 4 });
  await p.mouse.up();
  pixeles = await tinta(lienzo);
  return { via: 'raton', pixeles };
}

/**
 * «Mis trabajos» de punta a punta sobre la tarjeta de la orden: comenzar, pausar con motivo, volver a comenzar y terminar
 * (SPEC-TAL-003 §6.1 punto 12: a 390 y a 768 px). `medirAqui` mide cada pantalla en el aparato que se esté usando.
 */
async function trabajar(m, folio, medirAqui, prefijo) {
  const tarjeta = m
    .locator('[data-trabajo]')
    .filter({ hasText: `Orden ${folio}` })
    .first();
  await tarjeta.waitFor();
  await medirAqui('mis trabajos');
  await tarjeta.locator('[data-comenzar]').click();
  await tarjeta.locator('[data-pausar]').waitFor();
  await medirAqui('en curso');
  await foto(m, `${prefijo}1-en-curso`);
  await tarjeta.locator('[data-pausar]').click();
  const panel = tarjeta.locator('[data-panel]');
  await panel.waitFor();
  await panel.locator('[data-motivo]').fill('Espera de una herramienta');
  await medirAqui('pausar');
  await panel.locator('[data-guardar]').click();
  await m.locator('[data-hecho]', { hasText: 'Trabajo en pausa.' }).waitFor();
  await tarjeta.locator('[data-comenzar]').click();
  await m.locator('[data-hecho]', { hasText: 'Trabajo comenzado.' }).waitFor();
  await tarjeta.locator('[data-terminar]').click();
  await panel.waitFor();
  await panel.locator('[data-hecho-si]').check();
  await medirAqui('terminar');
  await panel.locator('[data-guardar]').click();
  await m.locator('[data-hecho]', { hasText: 'Trabajo terminado.' }).waitFor();
  await foto(m, `${prefijo}2-terminada`);
}

/** Lo que la API dice de las actividades de una orden: la terminada, cuántos tramos tuvo y cuántos cerró una pausa. */
function resumenDeActividades(r) {
  const todas = r?.elementos ?? [];
  const t = todas.find((a) => a.estado === 'terminada') ?? todas[0];
  return {
    actividades: todas.length,
    estado: t?.estado ?? null,
    tramos: t?.tramos?.length ?? 0,
    pausas: (t?.tramos ?? []).filter((x) => x.motivoPausa).length,
  };
}

/** `GET /core/archivos` responde la lista de metadatos; se acepta también una página por si cambia. */
const cuantosArchivos = (r) => (Array.isArray(r) ? r : (r?.datos ?? r?.elementos ?? [])).length;

/**
 * Control de calidad «Pasa» desde la ficha. En el teléfono la acción solo se ve con `.tambien-telefono` (M4): si la acción llegó del
 * servidor pero no se ve, se anota y el paso falla con ese motivo en lugar de esperar al botón.
 */
async function calidadPasa(p, folio, medirAqui, nombreFoto, anota) {
  await abrirOrden(p, folio);
  const boton = p.locator('[data-accion="registrarCalidad"]');
  await boton.waitFor({ state: 'attached' });
  anota.botonVisible = await boton.isVisible();
  if (!anota.botonVisible)
    throw new Error(
      'La acción «registrarCalidad» llegó en la orden pero no se ve en esta pantalla.',
    );
  await medirAqui('ficha con la acción de calidad');
  await boton.click();
  const panel = p.locator('app-taller-calidad');
  await panel.locator('[data-pasa]').waitFor();
  await panel.locator('[data-observaciones]').fill('Prueba de manejo sin ruido');
  await medirAqui('control de calidad');
  await panel.locator('[data-pasa]').click();
  await panel.locator('[data-hecho]').waitFor();
  await foto(p, nombreFoto);
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { pasos: [], tableta: [], telefono: [] });
  const leer = lector(s);
  const A = s.acceso;
  const tableta = comoTableta(navegador);
  const pieza = s.pieza;

  const saldoDeR = async () =>
    (await leer(`/inv/saldos?conceptoId=${s.piezaId}&almacenId=${s.almacenId}`)).datos?.[0] ?? {};
  const movimientosDeLaOrden = async () =>
    (
      (
        await leer(
          `/inv/movimientos?conceptoId=${s.piezaId}&almacenId=${s.almacenId}&pagina=1&tamano=50`,
        )
      ).datos ?? []
    ).filter((m) => String(m.origen?.tipo ?? '').startsWith('tal')).length;
  /** Lo que la API dice tras el paso: estado de la orden, existencia y reservado de R, movimientos de la orden. */
  const anotar = async (nombre) => {
    const o = R.ordenId ? await leer(`/tal/ordenes/${R.ordenId}`) : {};
    const sal = await saldoDeR();
    R.pasos.push({
      paso: nombre,
      estado: o.estado ?? null,
      existencia: sal.existencia,
      reservado: sal.reservado,
      movimientos: await movimientosDeLaOrden(),
    });
  };

  const asesorT = await entrar(tableta, 'asesor-tableta', A.asesor);
  const mecT = await entrar(tableta, 'mecanico-tableta', A.mecanico);
  const asesor = await entrar(navegador, 'asesor', A.asesor);
  const jefe = await entrar(navegador, 'jefe', A.jefe);
  const almacen = await entrar(navegador, 'almacenista', A.almacenista);
  const cajero = await entrar(navegador, 'cajero', s.cajero);

  // ---------------------------------------------------------------- 1. Recepción en tableta, con fotografía y aceptación.
  await paso(
    '1. Recibir la unidad en tableta (cliente, unidad, ficha, lista, pertenencias, fotografía y aceptación)',
    async () => {
      const p = asesorT.p;
      await irA(p, 'Taller', 'Recibir unidad');
      await p.getByRole('heading', { name: 'Recibir unidad' }).waitFor();
      await p.locator('[data-paso="cliente"]').waitFor();
      await medir(p, 'recepción', 'cliente');
      await p.getByLabel('Buscar cliente').fill('Transportes');
      await p.waitForTimeout(900); // la búsqueda espera a que se deje de escribir (como en anticipos)
      await p.locator('[data-elegir-cliente]').first().click();
      await elegirEnSelector(p, 'Unidad', new RegExp(s.unidad));
      await foto(p, 'T1-cliente-y-unidad');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="motivo"]').waitFor();
      await medir(p, 'recepción', 'motivo');
      await p.getByLabel('Motivo de ingreso').fill('Ruido al frenar');
      await p.getByLabel('Síntomas').fill('Rechina al soltar el pedal');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="ficha"]').waitFor();
      await medir(p, 'recepción', 'ficha');
      await p.getByLabel('Lectura de uso').fill('1500');
      await p.getByLabel('Nivel de combustible').selectOption({ index: 3 });
      await p.getByLabel('Condiciones de la unidad').fill('Golpe leve en la salpicadera');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="lista"]').waitFor();
      await medir(p, 'recepción', 'lista');
      const puntos = p.locator('[data-paso="lista"] select');
      for (let i = 0; i < (await puntos.count()); i++)
        await puntos.nth(i).selectOption({ index: 1 });
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="pertenencias"]').waitFor();
      await medir(p, 'recepción', 'pertenencias');
      await p.getByLabel('Descripción').fill('Gato hidráulico en la cajuela');
      await p.locator('[data-agregar-pertenencia]').click();
      await p.locator('[data-quitar-pertenencia]').waitFor();
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="revisar"]').waitFor();
      await medir(p, 'recepción', 'revisar');
      await foto(p, 'T2-revisar');
      await p.locator('[data-abrir]').click();

      // Las fotografías y la aceptación se suben después de abrir: la orden ya existe.
      await p.locator('[data-paso="fotos"]').waitFor();
      await medir(p, 'recepción', 'fotografías');
      const campo = p.locator('input[data-fotos]');
      R.campoFoto = { visible: (await campo.count()) > 0 && (await campo.first().isVisible()) };
      await campo.first().setInputFiles(archivoPng('frente.png'));
      await p.locator('[data-foto="subida"]').first().waitFor();
      R.campoFoto.subida = true;
      R.fotosSubidas = await p.locator('[data-foto="subida"]').count();
      await foto(p, 'T3-fotografia');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="firma"]').waitFor();
      await p.getByRole('radio', { name: 'Hoja firmada (archivo)' }).click();
      await p.getByLabel('Nombre de quien firma').fill('Persona Ficticia Cliente');
      await p.locator('[data-archivo]').setInputFiles(archivoPng('hoja-firmada.png'));
      await medir(p, 'recepción', 'aceptación');
      await p.locator('[data-aceptar]').click();
      await p.locator('[data-comprobante]').waitFor();
      R.comprobante = limpio(await p.locator('[data-comprobante]').innerText());
      await foto(p, 'T4-comprobante');
      await p.locator('[data-terminar]').click();
      await p.locator('#titulo-orden').waitFor();
      R.folio = limpio(await p.locator('#titulo-orden').innerText()).replace(/^Orden\s+/, '');
      R.ordenId = new URL(p.url()).pathname.split('/').filter(Boolean).pop();
      await anotar('1 recepción');
    },
  );

  // ---------------------------------------------------------------- 2. Diagnóstico: el jefe asigna al mecánico; el mecánico lo registra en tableta.
  await paso(
    '2. Asignar el diagnóstico (jefe) y registrar el hallazgo (mecánico, en tableta)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await asignar(p, 'diagnostico');
      await foto(p, 'D1-asignar-diagnostico');

      const m = mecT.p;
      await abrirOrden(m, R.folio);
      await pestana(m, 'Diagnóstico');
      await m.locator('[data-agregar-hallazgo]').click();
      await m.locator('[data-formulario-hallazgo]').waitFor();
      await medir(m, 'diagnóstico', 'hallazgo nuevo');
      await m.locator('[data-descripcion]').fill('Balata trasera gastada');
      await m.getByRole('radio', { name: 'Alta' }).click();
      await m.getByRole('radio', { name: 'Necesario' }).click();
      await m.locator('[data-guardar-hallazgo]').click();
      await m.locator('[data-hallazgo]').first().waitFor();
      await medir(m, 'diagnóstico', 'hallazgo guardado');
      await foto(m, 'D2-hallazgo');
      await anotar('2 diagnóstico');
    },
  );

  // ---------------------------------------------------------------- 3. Presupuesto 1 × S y 2 × R.
  await paso('3. Elaborar y presentar el presupuesto: 1 servicio y 2 refacciones', async () => {
    const p = asesor.p;
    await abrirOrden(p, R.folio);
    await pestana(p, 'Presupuesto');
    await p.locator('[data-crear]').click();
    await agregarLinea(p, 'Mano de obra', s.servicio.codigo, 1, 'Cambio de balatas traseras');
    await agregarLinea(p, 'Refacción', pieza.codigo, pieza.pide);
    await p.locator('[data-total]').waitFor();
    await foto(p, 'P1-presupuesto');
    R.presupuestoPantalla = limpio(await p.locator('[data-total]').innerText());
    await p.locator('[data-presentar]').click();
    await p.locator('[data-autorizar]').waitFor();
    await anotar('3 presupuesto');
  });

  // ---------------------------------------------------------------- 4. Autorización del cliente, por teléfono: reserva, no salida.
  await paso(
    '4. Registrar la autorización del cliente por teléfono (reserva de 2 refacciones)',
    async () => {
      await autorizarPorTelefono(asesor.p, ['A1-autorizacion', 'A2-reservado']);
      await anotar('4 autorización');
    },
  );

  // ---------------------------------------------------------------- 5. Asignar responsable y crear la actividad; solicitar y entregar la pieza.
  await paso(
    '5. Asignar responsable y bahía, crear la actividad, solicitar la pieza y entregarla al técnico',
    async () => {
      await prepararTrabajo(jefe.p, R.folio, 'E1-actividad-creada');

      const a = almacen.p;
      await irA(a, 'Taller', 'Surtido');
      await a.getByRole('heading', { name: 'Surtido del taller' }).waitFor();
      await a.locator('[data-pendiente]').first().waitFor();
      await a.locator('[data-elegir]').first().click();
      await a.locator('[data-panel-entrega]').waitFor();
      await a.locator('[data-cantidad]').fill(String(pieza.pide));
      await a.locator('[data-tecnico]').selectOption({ index: 1 });
      await foto(a, 'E2-entregar-pieza');
      await a.locator('[data-entregar]').click();
      await a.locator('[data-hecho]').waitFor();
      await anotar('5 entrega de la pieza');
    },
  );

  // ---------------------------------------------------------------- 6. Devolver 1 × R.
  await paso(
    '6. Devolver una refacción sobrante (la entrada queda referida a la salida)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await pestana(p, 'Trabajo');
      await p.locator('[data-refaccion] [data-devolver]').first().click();
      const f = p.locator('form:has(#devolucion-cantidad)');
      await f.waitFor();
      await f.locator('input[name="entrega-original"]').first().check();
      await f.locator('[data-cantidad]').fill(String(pieza.devuelve));
      await f.locator('[data-motivo]').selectOption('sobrante');
      await f.locator('input[name="condicion"][value="vendible"]').check();
      await f.locator('input[name="reponer"][value="no"]').check();
      await f.locator('[data-tecnico]').selectOption({ index: 1 });
      await foto(p, 'V1-devolver');
      await f.locator('[data-confirmar-devolucion]').click();
      await p.locator('[data-refacciones] [data-hecho]').waitFor();
      await anotar('6 devolución');
    },
  );

  // ---------------------------------------------------------------- 7. Actividad iniciada y terminada por el mecánico, en tableta.
  // SPEC-TAL-003 §6.1 punto 12 (IT-1204): a 768 px también se pausa y se vuelve a comenzar antes de terminar.
  await paso(
    '7. Comenzar, pausar, volver a comenzar y terminar la actividad (mecánico, en tableta)',
    async () => {
      const m = mecT.p;
      await irA(m, 'Taller', 'Mis trabajos');
      await trabajar(m, R.folio, (donde) => medir(m, 'actividades', donde), 'M');
      R.tabletaTrabajo = resumenDeActividades(await leer(`/tal/ordenes/${R.ordenId}/actividades`));
      await anotar('7 actividad terminada');
    },
  );

  // ---------------------------------------------------------------- 8. Terminar el trabajo y 9. Calidad.
  // IT-1204 (AC-1204-4): la calidad se registra en una tableta de 768 × 1024 y se mide como el resto de la fase.
  await paso(
    '8. Terminar el trabajo (jefe) y pasar el control de calidad (jefe, en tableta)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await p.locator('[data-accion="terminarTrabajo"]').click();
      await p.locator('[data-trabajo-terminado]').waitFor();
      await foto(p, 'C1-trabajo-terminado');
      await anotar('8 trabajo terminado');
      const jefeT = await entrar(tableta, 'jefe-tableta', A.jefe);
      const t = jefeT.p;
      await calidadPasa(
        t,
        R.folio,
        (donde) => medir(t, 'calidad', donde, ACCIONES_TACTILES),
        'C2-calidad',
        (R.tabletaCalidad = {}),
      );
      await anotar('9 calidad');
    },
  );

  // ---------------------------------------------------------------- 10. Cierre técnico: un documento comercial, sin tocar inventario.
  await paso(
    '10. Cierre técnico: el documento comercial nace aquí y el inventario no se mueve',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await pestana(p, 'Entrega');
      await p.locator('[data-total]').first().waitFor();
      R.cierrePantalla = limpio(await p.locator('[data-total]').first().innerText());
      await foto(p, 'K1-cierre');
      await p.locator('[data-cerrar]').click();
      await p.locator('[data-cerrada]').waitFor();
      await foto(p, 'K2-cerrada');
      await anotar('10 cierre técnico');
    },
  );

  // ---------------------------------------------------------------- 11. Cobro en caja: pago en el turno y ningún movimiento de inventario.
  await paso('11. Cobrar el documento en caja (el cobro no mueve inventario)', async () => {
    const p = cajero.p;
    await irA(p, 'Caja', 'Mi turno');
    await p.getByText('Abrir turno').first().waitFor();
    await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
    await p.getByRole('option', { name: /C1/ }).click();
    await p.getByLabel('Fondo inicial').fill('500');
    await p.getByRole('button', { name: 'Abrir turno' }).click();
    await p.locator('[data-turno-abierto]').waitFor();
    await irA(p, 'Caja', 'Pendientes de cobro');
    await p.locator('[data-insignia-taller]').first().waitFor();
    await foto(p, 'B1-pendientes');
    await p
      .getByRole('button', { name: /^Cobrar /, exact: false })
      .first()
      .click();
    await p.locator('app-cobro-dialogo [data-total] strong').waitFor();
    R.cobroPantalla = limpio(await p.locator('app-cobro-dialogo [data-total] strong').innerText());
    await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    await foto(p, 'B2-cobrado');
    await p.locator('.cobro [data-nueva-venta]').click();
    await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
    await anotar('11 cobro en caja');
  });

  // ---------------------------------------------------------------- 12. Entrega de la unidad.
  // IT-1204 (AC-1204-4): la entrega se hace en la tableta de 768 × 1024 y se mide.
  await paso(
    '12. Entregar la unidad en tableta (lectura de salida, quien recibe y aceptación)',
    async () => {
      const p = asesorT.p;
      await abrirOrden(p, R.folio);
      await pestana(p, 'Entrega');
      await p.locator('[data-lectura]').fill('1600');
      await p.locator('[data-recibio]').fill('Persona Ficticia Recibe');
      await p.getByRole('radio', { name: 'No firma: motivo' }).click();
      await p.locator('[data-motivo]').fill('Firmó en papel');
      await medir(p, 'entrega', 'entrega', ACCIONES_TACTILES);
      await foto(p, 'F1-entrega');
      await p.locator('[data-entregar]').click();
      await p.locator('[data-entregada]').waitFor();
      await foto(p, 'F2-entregada');
      await anotar('12 entrega de la unidad');
    },
  );

  // ================================================================ Fase «teléfono» (IT-1204; FR-TAL-048, SPEC-TAL-003 §6.1 punto 12).
  // Una segunda orden, en la unidad 2 y con la pieza 2 (no toca lo que se comprueba de la primera). En el teléfono: recepción, hallazgo,
  // «Mis trabajos», calidad y entrega; en la PC lo que el teléfono deja de lectura; el surtido, en tableta y con dos toques seguidos.
  const telefono = comoTelefono(navegador);
  const F = (R.telefonoResultado = {});
  const D2 = (R.dobleToque = {});
  const asesorF = await entrar(telefono, 'asesor-telefono', A.asesor);
  const mecF = await entrar(telefono, 'mecanico-telefono', A.mecanico);
  const jefeF = await entrar(telefono, 'jefe-telefono', A.jefe);

  // ---------------------------------------------------------------- 13. Recepción en teléfono.
  await paso(
    '13. Recibir la segunda unidad en teléfono (fotografía por el campo de archivo y firma con el dedo)',
    async () => {
      const p = asesorF.p;
      const medirAqui = (donde) => medirTelefono(p, 'recepción', donde);
      await irA(p, 'Taller', 'Recibir unidad');
      await p.getByRole('heading', { name: 'Recibir unidad' }).waitFor();
      await p.locator('[data-paso="cliente"]').waitFor();
      await p.getByLabel('Buscar cliente').fill('Transportes');
      await p.waitForTimeout(900); // la búsqueda espera a que se deje de escribir
      await p.locator('[data-elegir-cliente]').first().waitFor();
      await medirAqui('cliente');
      await p.locator('[data-elegir-cliente]').first().click();
      await elegirEnSelector(p, 'Unidad', new RegExp(s.unidad2));
      await foto(p, 'TEL1-cliente-y-unidad');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="motivo"]').waitFor();
      await medirAqui('motivo');
      await p.getByLabel('Motivo de ingreso').fill('Vibración al acelerar');
      await p.getByLabel('Síntomas').fill('Se siente en el volante arriba de 60 km/h');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="ficha"]').waitFor();
      await medirAqui('ficha');
      await p.getByLabel('Lectura de uso').fill('800');
      await p.getByLabel('Nivel de combustible').selectOption({ index: 2 });
      await p.getByLabel('Condiciones de la unidad').fill('Sin daños visibles');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="lista"]').waitFor();
      await medirAqui('lista');
      const puntos = p.locator('[data-paso="lista"] select');
      for (let i = 0; i < (await puntos.count()); i++)
        await puntos.nth(i).selectOption({ index: 1 });
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="pertenencias"]').waitFor();
      await p.getByLabel('Descripción').fill('Cables pasacorriente en el asiento trasero');
      await p.locator('[data-agregar-pertenencia]').click();
      await p.locator('[data-quitar-pertenencia]').waitFor();
      await medirAqui('pertenencias');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="revisar"]').waitFor();
      await medirAqui('revisar');
      await p.locator('[data-abrir]').click();

      await p.locator('[data-paso="fotos"]').waitFor();
      await medirAqui('fotografías');
      await p.locator('input[data-fotos]').first().setInputFiles(archivoPng('tablero.png'));
      await p.locator('[data-foto="subida"]').first().waitFor();
      F.recepcion = { fotosSubidas: await p.locator('[data-foto="subida"]').count() };
      await foto(p, 'TEL2-fotografia');
      await p.locator('[data-siguiente]').click();

      await p.locator('[data-paso="firma"]').waitFor();
      await p.getByRole('radio', { name: 'Firma en pantalla' }).click();
      await p.getByLabel('Nombre de quien firma').fill('Persona Ficticia Cliente');
      await p.locator('[data-abrir-firma]').click();
      await medirAqui('firma en pantalla');
      F.recepcion.trazo = await firmarConElDedo(p);
      await p.locator('[data-guardar-firma]').click();
      await p.locator('[data-firma-lista]').waitFor();
      await medirAqui('aceptación');
      await p.locator('[data-aceptar]').click();
      await p.locator('[data-comprobante]').waitFor();
      await medirAqui('comprobante');
      await foto(p, 'TEL3-comprobante');
      await p.locator('[data-terminar]').click();
      await p.locator('#titulo-orden').waitFor();
      F.folio = limpio(await p.locator('#titulo-orden').innerText()).replace(/^Orden\s+/, '');
      F.ordenId = new URL(p.url()).pathname.split('/').filter(Boolean).pop();
      const o = await leer(`/tal/ordenes/${F.ordenId}`);
      const recepcion = await leer(`/tal/ordenes/${F.ordenId}/recepcion`);
      Object.assign(F.recepcion, {
        estado: o.estado ?? null,
        fotos: cuantosArchivos(
          await leer(`/core/archivos?entidad=tal_orden_ingreso&entidadId=${F.ordenId}`),
        ),
        firmas: cuantosArchivos(
          await leer(`/core/archivos?entidad=tal_orden_firma_ingreso&entidadId=${F.ordenId}`),
        ),
        aceptacionNombre: recepcion.aceptacionNombre ?? null,
        pertenencias: (recepcion.pertenencias ?? []).length,
      });
    },
  );

  // ---------------------------------------------------------------- 14. Hallazgo con fotografía en teléfono.
  await paso(
    '14. Asignar el diagnóstico (jefe, en PC) y registrar un hallazgo con fotografía (mecánico, en teléfono)',
    async () => {
      await abrirOrden(jefe.p, F.folio);
      await asignar(jefe.p, 'diagnostico');

      const m = mecF.p;
      await abrirOrden(m, F.folio);
      await pestana(m, 'Diagnóstico');
      await m.locator('[data-agregar-hallazgo]').click();
      const formulario = m.locator('[data-formulario-hallazgo]');
      await formulario.waitFor();
      await formulario.locator('[data-descripcion]').fill('Soporte del motor flojo');
      await m.getByRole('radio', { name: 'Alta' }).click();
      await m.getByRole('radio', { name: 'Necesario' }).click();
      await medirTelefono(m, 'diagnóstico', 'hallazgo nuevo');
      await m.locator('[data-guardar-hallazgo]').click();
      // Un hallazgo nuevo abre enseguida sus fotografías: la cámara es el campo de archivo.
      const fotos = m.locator('[data-fotos-hallazgo]');
      await fotos.waitFor();
      await fotos.locator('input[data-fotos]').setInputFiles(archivoPng('soporte.png'));
      await fotos.locator('[data-foto="subida"]').first().waitFor();
      await medirTelefono(m, 'diagnóstico', 'fotografía del hallazgo');
      await foto(m, 'TEL4-hallazgo');
      const hallazgos = (await leer(`/tal/ordenes/${F.ordenId}/hallazgos`)).elementos ?? [];
      F.hallazgo = {
        hallazgos: hallazgos.length,
        fotos: hallazgos[0]
          ? cuantosArchivos(
              await leer(`/core/archivos?entidad=tal_hallazgo&entidadId=${hallazgos[0].id}`),
            )
          : 0,
      };
    },
  );

  // ---------------------------------------------------------------- 15. Presupuesto y autorización (de lectura en teléfono: en la PC).
  await paso(
    '15. Presupuestar 1 servicio y 2 piezas 2 y registrar la autorización (asesor, en PC)',
    async () => {
      const p = asesor.p;
      await abrirOrden(p, F.folio);
      await pestana(p, 'Presupuesto');
      await p.locator('[data-crear]').click();
      await agregarLinea(p, 'Mano de obra', s.servicio.codigo, 1, 'Cambio del soporte del motor');
      await agregarLinea(p, 'Refacción', s.pieza2.codigo, s.pieza2.pide);
      await p.locator('[data-total]').waitFor();
      await p.locator('[data-presentar]').click();
      await p.locator('[data-autorizar]').waitFor();
      await autorizarPorTelefono(p);
    },
  );

  // ---------------------------------------------------------------- 16. Surtido en tableta: dos toques seguidos en «Entregar».
  await paso(
    '16. Pedir la pieza (jefe, en PC) y entregarla en tableta con dos toques seguidos en «Entregar» (una sola entrega)',
    async () => {
      await prepararTrabajo(jefe.p, F.folio);
      const almacenT = await entrar(tableta, 'almacenista-tableta', A.almacenista);
      const a = almacenT.p;
      await irA(a, 'Taller', 'Surtido');
      await a.getByRole('heading', { name: 'Surtido del taller' }).waitFor();
      const fila = a
        .locator('[data-pendiente]')
        .filter({ hasText: `Orden ${F.folio}` })
        .filter({ hasText: s.pieza2.codigo })
        .first();
      const panel = a.locator('[data-panel-entrega]');
      const resultado = a.locator('[data-hecho], [data-error-envio]');
      const abrirEntrega = async () => {
        await fila.locator('[data-elegir]').click();
        await panel.waitFor();
        await a.locator('[data-hecho]').waitFor({ state: 'detached' });
        // Se entrega 1 de 2: queda pendiente y un segundo envío que se colara también se podría registrar (sin el tope del servidor).
        await panel.locator('[data-cantidad]').fill('1');
        await panel.locator('[data-tecnico]').selectOption({ index: 1 });
      };
      const lineaDeLaPieza = async () =>
        ((await leer(`/tal/ordenes/${F.ordenId}/lineas`)).elementos ?? []).find(
          (l) => l.codigo === s.pieza2.codigo,
        );
      const conteo = async () => {
        const l = await lineaDeLaPieza();
        const entregas = l
          ? ((await leer(`/tal/ordenes/${F.ordenId}/lineas/${l.lineaId}/entregas`)).elementos ?? [])
          : [];
        const movimientos =
          (
            await leer(
              `/inv/movimientos?conceptoId=${s.pieza2Id}&almacenId=${s.almacenId}&pagina=1&tamano=50`,
            )
          ).datos ?? [];
        return {
          linea: Boolean(l),
          entregas: entregas.filter((e) => e.sentido === 'entrega').length,
          salidas: movimientos.filter((m) => m.tipo === 'salida_consumo_orden').length,
          consumida: l?.consumida ?? null,
        };
      };

      await fila.waitFor();
      await abrirEntrega();
      await medir(a, 'surtido', 'entregar la pieza', ACCIONES_TACTILES);
      await foto(a, 'TEL5-surtido-doble-toque');
      const boton = panel.locator('[data-entregar]');
      await boton.scrollIntoViewIfNeeded();
      const caja = await boton.boundingBox();
      const x = caja.x + caja.width / 2;
      const y = caja.y + caja.height / 2;
      // Los dos toques caen sobre «Entregar» (si no, la prueba no probaría nada).
      D2.objetivo = await a.evaluate(
        ([px, py]) => Boolean(document.elementFromPoint(px, py)?.closest('[data-entregar]')),
        [x, y],
      );
      let envios = 0;
      const contar = (q) => {
        if (
          q.method() === 'POST' &&
          /\/tal\/ordenes\/[^/]+\/lineas\/[^/]+\/entregas$/.test(new URL(q.url()).pathname)
        )
          envios++;
      };
      a.on('request', contar);
      await a.touchscreen.tap(x, y);
      await a.touchscreen.tap(x, y);
      await resultado.first().waitFor();
      await a.waitForTimeout(1500); // un segundo envío, si salió, también termina
      a.off('request', contar);
      D2.envios = envios;
      D2.aviso = limpio(await resultado.first().innerText());
      D2.trasDobleToque = await conteo();
      // Lo que falta (1) se entrega con un solo toque para poder terminar el trabajo; con dos entregas ya no queda pendiente.
      if ((D2.trasDobleToque.consumida ?? 0) < s.pieza2.pide) {
        await abrirEntrega();
        await panel.locator('[data-entregar]').click();
        await a.locator('[data-hecho]').waitFor();
      }
      D2.final = await conteo();
    },
  );

  // ---------------------------------------------------------------- 17. «Mis trabajos» en teléfono.
  await paso(
    '17. Comenzar, pausar, volver a comenzar y terminar la actividad (mecánico, en teléfono)',
    async () => {
      const m = mecF.p;
      await irA(m, 'Taller', 'Mis trabajos');
      await trabajar(m, F.folio, (donde) => medirTelefono(m, 'actividades', donde), 'TEL6-');
      F.actividad = resumenDeActividades(await leer(`/tal/ordenes/${F.ordenId}/actividades`));
    },
  );

  // ---------------------------------------------------------------- 18. Calidad en teléfono.
  await paso(
    '18. Terminar el trabajo (jefe, en PC) y pasar el control de calidad (jefe, en teléfono)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, F.folio);
      await p.locator('[data-accion="terminarTrabajo"]').click();
      await p.locator('[data-trabajo-terminado]').waitFor();
      const t = jefeF.p;
      F.calidad = {};
      await calidadPasa(
        t,
        F.folio,
        (donde) => medirTelefono(t, 'calidad', donde),
        'TEL7-calidad',
        F.calidad,
      );
      const rondas = (await leer(`/tal/ordenes/${F.ordenId}/calidad`)).elementos ?? [];
      F.calidad.rondas = rondas.length;
      F.calidad.resultado = [...rondas].sort((x, y) => x.ronda - y.ronda).pop()?.resultado ?? null;
    },
  );

  // ---------------------------------------------------------------- 19. Cierre y cobro (en teléfono el cierre es de lectura).
  await paso('19. Cierre técnico (jefe, en PC) y cobro en caja de la segunda orden', async () => {
    const p = jefe.p;
    await abrirOrden(p, F.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-total]').first().waitFor();
    await p.locator('[data-cerrar]').click();
    await p.locator('[data-cerrada]').waitFor();

    const c = cajero.p; // el turno sigue abierto desde el paso 11
    await irA(c, 'Caja', 'Pendientes de cobro');
    await c.locator('[data-insignia-taller]').first().waitFor();
    await c
      .getByRole('button', { name: /^Cobrar /, exact: false })
      .first()
      .click();
    await c.locator('app-cobro-dialogo [data-total] strong').waitFor();
    await c.locator('.cobro [data-forma="efectivo"] input').press('Enter');
    await c.locator('.cobro [data-registrado]').waitFor();
    await c.locator('.cobro [data-nueva-venta]').click();
    await c.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
  });

  // ---------------------------------------------------------------- 20. Entrega en teléfono.
  await paso(
    '20. Entregar la segunda unidad en teléfono (quien recibe y firma con el dedo)',
    async () => {
      const p = asesorF.p;
      await abrirOrden(p, F.folio);
      await pestana(p, 'Entrega');
      await p.locator('[data-lectura]').fill('820');
      await p.locator('[data-recibio]').fill('Persona Ficticia Recibe');
      await p.getByRole('radio', { name: 'Firma en pantalla' }).click();
      await p.locator('[data-abrir-firma]').click();
      await medirTelefono(p, 'entrega', 'firma en pantalla');
      F.entrega = { trazo: await firmarConElDedo(p) };
      await p.locator('[data-guardar-firma]').click();
      await p.locator('[data-firma-lista]').waitFor();
      await medirTelefono(p, 'entrega', 'entrega');
      await foto(p, 'TEL8-entrega');
      await p.locator('[data-entregar]').click();
      await p.locator('[data-entregada]').waitFor();
      await foto(p, 'TEL9-entregada');
      const o = await leer(`/tal/ordenes/${F.ordenId}`);
      const e = (await leer(`/tal/ordenes/${F.ordenId}/entrega`)).entrega ?? null;
      Object.assign(F.entrega, {
        estado: o.estado ?? null,
        registrada: Boolean(e),
        sinAceptacionMotivo: e?.sinAceptacionMotivo ?? null,
        aceptacionArchivo: Boolean(e?.aceptacionArchivoId),
      });
    },
  );
}
