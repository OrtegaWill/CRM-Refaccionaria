// Guion de taller (IT-771; PI-TAL-01 y CP-TAL-54). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Cuatro personas con los roles de origen
// del servidor (asesor, jefe de taller, mecánico, almacenista) y la caja del cajero sembrado. Todo se opera con clics y teclado sobre elementos nativos;
// NUNCA `page.goto`. Lo que cada paso debe dejar en inventario y en la orden se lee de la API con el administrador (solo lectura) y se guarda en
// `observado.datos.pasos`; las comprobaciones contra el cálculo propio y la base las hace `taller.mjs`.
// Fase «tableta» (CP-TAL-54): recepción, diagnóstico y actividades se hacen en una tableta de 768 × 1024 con pantalla táctil.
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

/** Mide la pantalla de una tableta: ventana, desplazamiento horizontal, tamaño y tipo de cada botón de acción y el campo de fotografía. */
async function medir(p, fase, donde) {
  await p.waitForTimeout(400);
  const m = await p.evaluate(() => {
    const visible = (e) => {
      const r = e.getBoundingClientRect();
      const c = getComputedStyle(e);
      return r.width > 0 && r.height > 0 && c.visibility !== 'hidden' && c.display !== 'none';
    };
    const acciones = [
      ...document.querySelectorAll(
        [
          '[data-siguiente]',
          '[data-anterior]',
          '[data-abrir]',
          '[data-terminar]',
          '[data-comenzar]',
          '[data-agregar-hallazgo]',
          '[data-guardar-hallazgo]',
          '[data-agregar-pertenencia]',
          '[data-aceptar]',
          '[data-guardar]',
        ].join(','),
      ),
    ].filter(visible);
    return {
      ventana: { width: innerWidth, height: innerHeight },
      tactil: navigator.maxTouchPoints > 0,
      scrollWidth: document.documentElement.scrollWidth,
      clientWidth: document.documentElement.clientWidth,
      botones: acciones.map((e) => {
        const r = e.getBoundingClientRect();
        return {
          nombre: (e.getAttribute('aria-label') || e.textContent || '').trim().slice(0, 40),
          etiqueta: e.tagName,
          ancho: Math.round(r.width),
          alto: Math.round(r.height),
        };
      }),
    };
  });
  (observado.datos.tableta ??= []).push({ fase, donde, ...m });
  // IT-1122: la misma pantalla, sin botones tapados ni fuera de la ventana en la tableta (AC-1122-1) y a 1280 × 720 (AC-1122-2).
  await sinDesbordeHorizontal(p, `768×1024 ${donde}`);
  const antes = p.viewportSize();
  await p.setViewportSize({ width: 1280, height: 720 });
  await sinDesbordeHorizontal(p, `1280×720 ${donde}`);
  await p.setViewportSize(antes);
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

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { pasos: [], tableta: [] });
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
    const agregar = async (tipo, codigo, cantidad, descripcion) => {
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
    };
    await agregar('Mano de obra', s.servicio.codigo, 1, 'Cambio de balatas traseras');
    await agregar('Refacción', pieza.codigo, pieza.pide);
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
      const p = asesor.p;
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
      await foto(p, 'A1-autorizacion');
      await p.locator('[data-registrar]').click();
      await p.locator('[data-resultado]').waitFor();
      await foto(p, 'A2-reservado');
      await p.locator('[data-resultado] [data-cerrar]').click();
      await anotar('4 autorización');
    },
  );

  // ---------------------------------------------------------------- 5. Asignar responsable y crear la actividad; solicitar y entregar la pieza.
  await paso(
    '5. Asignar responsable y bahía, crear la actividad, solicitar la pieza y entregarla al técnico',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await asignar(p, 'responsable');
      await p.locator('[data-propuesta]').first().waitFor();
      await p.locator('[data-tecnico-actividad]').first().selectOption({ index: 1 });
      await p.locator('[data-estimado]').first().fill('30');
      await p.locator('[data-crear-actividad]').first().click();
      await p.locator('[data-actividad]').first().waitFor();
      await foto(p, 'E1-actividad-creada');
      await p.locator('[data-cerrar-asignacion]').click();

      await pestana(p, 'Trabajo');
      await p.locator('[data-solicitar-todo]').click();
      await p.locator('[data-refacciones] [data-hecho]').waitFor();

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
  await paso('7. Comenzar y terminar la actividad (mecánico, en tableta)', async () => {
    const m = mecT.p;
    await irA(m, 'Taller', 'Mis trabajos');
    await m.locator('[data-trabajo]').first().waitFor();
    await medir(m, 'actividades', 'mis trabajos');
    await m.locator('[data-comenzar]').first().click();
    await m.locator('[data-terminar]').first().waitFor();
    await medir(m, 'actividades', 'en curso');
    await foto(m, 'M1-en-curso');
    await m.locator('[data-terminar]').first().click();
    await m.locator('[data-panel]').waitFor();
    await m.locator('[data-hecho-si]').check();
    await medir(m, 'actividades', 'terminar');
    await m.locator('[data-panel] [data-guardar]').click();
    await m.locator('[data-hecho]').first().waitFor();
    await foto(m, 'M2-terminada');
    await anotar('7 actividad terminada');
  });

  // ---------------------------------------------------------------- 8. Terminar el trabajo y 9. Calidad.
  await paso('8. Terminar el trabajo (jefe) y pasar el control de calidad', async () => {
    const p = jefe.p;
    await abrirOrden(p, R.folio);
    await p.locator('[data-accion="terminarTrabajo"]').click();
    await p.locator('[data-trabajo-terminado]').waitFor();
    await foto(p, 'C1-trabajo-terminado');
    await anotar('8 trabajo terminado');
    await p.locator('[data-accion="registrarCalidad"]').click();
    await p.locator('app-taller-calidad [data-observaciones]').fill('Prueba de manejo sin ruido');
    await p.locator('app-taller-calidad [data-pasa]').click();
    await p.locator('app-taller-calidad [data-hecho]').waitFor();
    await foto(p, 'C2-calidad');
    await anotar('9 calidad');
  });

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
  await paso('12. Entregar la unidad (lectura de salida, quien recibe y aceptación)', async () => {
    const p = asesor.p;
    await abrirOrden(p, R.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-lectura]').fill('1600');
    await p.locator('[data-recibio]').fill('Persona Ficticia Recibe');
    await p.getByRole('radio', { name: 'No firma: motivo' }).click();
    await p.locator('[data-motivo]').fill('Firmó en papel');
    await foto(p, 'F1-entrega');
    await p.locator('[data-entregar]').click();
    await p.locator('[data-entregada]').waitFor();
    await foto(p, 'F2-entregada');
    await anotar('12 entrega de la unidad');
  });
}
