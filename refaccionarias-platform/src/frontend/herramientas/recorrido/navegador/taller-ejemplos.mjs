// Guion de los ejemplos §14.1, §14.2 y §14.3 de taller (IT-1203, IT-1205, IT-1231; SPEC-TAL-004 §14; SPEC-TAL-001 §H, OC-28). Corre DENTRO del
// contenedor de Playwright: ver `guion.mjs`. Lleva las órdenes por las pantallas con cuatro personas de roles de origen (asesor, jefe de
// taller, mecánico, almacenista), el cajero sembrado y, donde el servidor pide autorización (428), el supervisor sembrado en la terminal de
// quien pide: clics y teclado sobre elementos nativos, NUNCA `page.goto`. Las únicas operaciones fuera de pantalla son las compras (paso 10
// de §14.1 y paso 4 de §14.3), que son de COM y entran por su API (IT-582 D2). Tras cada paso se lee de la API, con el administrador y solo
// para leer, lo que la tabla de §14.1 pide (estado, R en el vendible y en el no vendible, la línea de R, movimientos de la orden, documentos
// y lo cobrado) y se guarda en `observado.datos.pasos`; después la orden de §14.2 (IT-1205), con su tabla en `observado.datos.e142.pasos`
// (F, H y P, sus líneas, movimientos, documentos, anticipo y dinero recibido), y la de §14.3 (IT-1231), con su tabla en
// `observado.datos.e143.pasos` (R y Q, sus líneas, movimientos, documentos y anticipo en poder del taller). Las comprobaciones las hace
// `taller-ejemplos.mjs`.
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

// Un PNG válido de 1 × 1 (inventado): la fotografía de ingreso y la hoja firmada.
const PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
  'base64',
);
const archivoPng = (nombre) => ({ name: nombre, mimeType: 'image/png', buffer: PNG });

/** La API con el administrador. Renueva su sesión cada 10 minutos: el token vive 15. */
function api(s) {
  let token = null;
  let desde = 0;
  const cabeceras = (extra = {}) => ({
    'Content-Type': 'application/json',
    'X-Dispositivo': s.tokenTerminal,
    ...extra,
  });
  const sesion = async () => {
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
    return token;
  };
  return {
    leer: async (ruta) => {
      const r = await fetch(s.api + ruta, {
        headers: cabeceras({ Authorization: `Bearer ${await sesion()}` }),
      });
      return r.json();
    },
    publicar: async (ruta, cuerpo) => {
      const r = await fetch(s.api + ruta, {
        method: 'POST',
        headers: cabeceras({
          Authorization: `Bearer ${await sesion()}`,
          'Idempotency-Key': crypto.randomUUID(),
        }),
        body: JSON.stringify(cuerpo),
      });
      const texto = await r.text();
      if (r.status !== 201) throw new Error(`POST ${ruta} -> ${r.status}: ${texto.slice(0, 400)}`);
      return r.status;
    },
  };
}

/** La pantalla de la orden desde la lista: busca por folio y abre con doble clic en la fila. */
async function abrirOrden(p, folio) {
  await irA(p, 'Taller', 'Órdenes');
  await p.getByLabel('Buscar orden').fill(folio);
  await p.waitForTimeout(900);
  const fila = p.getByRole('row').filter({ hasText: folio }).first();
  await fila.waitFor();
  await fila.dblclick();
  await p.getByRole('heading', { name: `Orden ${folio}` }).waitFor();
}

const pestana = (p, nombre) => p.getByRole('tab', { name: nombre }).click();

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

/** En «Surtido del taller» (almacenista): elige la línea de R y deja listo el panel con la cantidad y el técnico. */
async function panelDeEntrega(a, codigo, cantidad) {
  await irA(a, 'Taller', 'Surtido');
  await a.getByRole('heading', { name: 'Surtido del taller' }).waitFor();
  const fila = a.locator('[data-pendiente]').filter({ hasText: codigo }).first();
  await fila.waitFor();
  await fila.locator('[data-elegir]').click();
  const panel = a.locator('[data-panel-entrega]');
  await panel.waitFor();
  await panel.locator('[data-cantidad]').fill(String(cantidad));
  await panel.locator('[data-tecnico]').selectOption({ index: 1 });
  return panel;
}

/** Entrega por la pantalla del almacenista; espera el aviso de hecho. */
async function entregar(a, codigo, cantidad, captura) {
  const panel = await panelDeEntrega(a, codigo, cantidad);
  await foto(a, captura);
  await panel.locator('[data-entregar]').click();
  await panel.waitFor({ state: 'detached' });
  await a.locator('[data-hecho]').waitFor();
}

/** El trabajo de S en «Mis trabajos» del mecánico (por su descripción; si no la muestra, el primero). */
async function trabajoDeS(m, descripcion) {
  await irA(m, 'Taller', 'Mis trabajos');
  await m.locator('[data-trabajo]').first().waitFor();
  const deS = m.locator('[data-trabajo]').filter({ hasText: descripcion });
  return (await deS.count()) ? deS.first() : m.locator('[data-trabajo]').first();
}

/** Recepción completa (asesor): cliente y unidad, motivo, ficha, lista, pertenencias, fotos y hoja firmada. Da el folio y el id. */
async function recibir(p, unidad, lectura) {
  await irA(p, 'Taller', 'Recibir unidad');
  await p.getByRole('heading', { name: 'Recibir unidad' }).waitFor();
  await p.locator('[data-paso="cliente"]').waitFor();
  await p.getByLabel('Buscar cliente').fill('Transportes');
  await p.waitForTimeout(900); // la búsqueda espera a que se deje de escribir
  await p.locator('[data-elegir-cliente]').first().click();
  await elegirEnSelector(p, 'Unidad', new RegExp(unidad));
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="motivo"]').waitFor();
  await p.getByLabel('Motivo de ingreso').fill('Ruido al frenar');
  await p.getByLabel('Síntomas').fill('Rechina al soltar el pedal');
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="ficha"]').waitFor();
  await p.getByLabel('Lectura de uso').fill(lectura);
  await p.getByLabel('Nivel de combustible').selectOption({ index: 3 });
  await p.getByLabel('Condiciones de la unidad').fill('Sin golpes');
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="lista"]').waitFor();
  const puntos = p.locator('[data-paso="lista"] select');
  for (let i = 0; i < (await puntos.count()); i++) await puntos.nth(i).selectOption({ index: 1 });
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="pertenencias"]').waitFor();
  await p.getByLabel('Descripción').fill('Gato hidráulico en la cajuela');
  await p.locator('[data-agregar-pertenencia]').click();
  await p.locator('[data-quitar-pertenencia]').waitFor();
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="revisar"]').waitFor();
  await p.locator('[data-abrir]').click();

  await p.locator('[data-paso="fotos"]').waitFor();
  await p.locator('input[data-fotos]').first().setInputFiles(archivoPng('frente.png'));
  await p.locator('[data-foto="subida"]').first().waitFor();
  await p.locator('[data-siguiente]').click();

  await p.locator('[data-paso="firma"]').waitFor();
  await p.getByRole('radio', { name: 'Hoja firmada (archivo)' }).click();
  await p.getByLabel('Nombre de quien firma').fill('Persona Ficticia Cliente');
  await p.locator('[data-archivo]').setInputFiles(archivoPng('hoja-firmada.png'));
  await p.locator('[data-aceptar]').click();
  await p.locator('[data-comprobante]').waitFor();
  await p.locator('[data-terminar]').click();
  await p.locator('#titulo-orden').waitFor();
  return {
    folio: limpio(await p.locator('#titulo-orden').innerText()).replace(/^Orden\s+/, ''),
    ordenId: new URL(p.url()).pathname.split('/').filter(Boolean).pop(),
  };
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { pasos: [] });
  const A = s.acceso;
  const { leer, publicar } = api(s);
  const pieza = s.pieza;

  const saldo = async (almacen) =>
    (await leer(`/inv/saldos?conceptoId=${s.piezaId}&almacenId=${almacen}`)).datos?.[0] ?? {};
  /** Los movimientos de R en los dos almacenes: los de la orden (origen TAL) y todos. */
  const movimientos = async () => {
    const todos = [];
    for (const almacen of [s.almacenId, s.noVendibleId])
      todos.push(
        ...((
          await leer(
            `/inv/movimientos?conceptoId=${s.piezaId}&almacenId=${almacen}&pagina=1&tamano=50`,
          )
        ).datos ?? []),
      );
    return {
      tal: todos.filter((m) => String(m.origen?.tipo ?? '').startsWith('tal')).length,
      todos: todos.length,
    };
  };
  /** Lo que la tabla de §14.1 pide tras el paso `n`, leído de la API. */
  const anotar = async (n) => {
    const o = await leer(`/tal/ordenes/${R.ordenId}`);
    const lineas = (await leer(`/tal/ordenes/${R.ordenId}/lineas`)).elementos ?? [];
    const lr = lineas.find((l) => l.tipo === 'refaccion');
    const ls = lineas.find((l) => l.tipo === 'manoObra');
    if (lr) R.lineaR = lr.lineaId;
    if (ls) R.lineaS = ls.lineaId;
    const [v, nv, mov] = [
      await saldo(s.almacenId),
      await saldo(s.noVendibleId),
      await movimientos(),
    ];
    // En este entorno (recorrido pedido solo) no hay más documentos de venta que los de la orden.
    const docs = await leer('/ven/documentos?pagina=1&tamano=50');
    let cobrado = 0;
    if (R.cierre?.id) {
      const d = await leer(`/ven/documentos/${R.cierre.id}`);
      cobrado = Math.round(Number(d.total) * 100) - Math.round(Number(d.saldoPorPagar) * 100);
    }
    R.pasos.push({
      paso: n,
      estado: o.estado ?? null,
      version: o.version ?? null,
      existencia: Number(v.existencia ?? 0),
      reservado: Number(v.reservado ?? 0),
      noVendible: Number(nv.existencia ?? 0),
      lineaR: lr
        ? {
            autorizada: lr.autorizada,
            consumida: lr.consumida,
            noRequerida: lr.noRequerida,
            reservada: lr.reservada,
            porSurtir: lr.porSurtir,
            cobrada: lr.cobrada,
          }
        : null,
      movimientos: mov.tal,
      movimientosTodos: mov.todos,
      documentos: docs.total ?? docs.datos?.length ?? null,
      cobrado,
    });
  };

  const asesor = await entrar(navegador, 'asesor', A.asesor);
  const jefe = await entrar(navegador, 'jefe', A.jefe);
  const mec = await entrar(navegador, 'mecanico', A.mecanico);
  const almacen = await entrar(navegador, 'almacenista', A.almacenista);
  const cajero = await entrar(navegador, 'cajero', s.cajero);

  // ---------------------------------------------------------------- 1. Abrir y recibir.
  await paso('1. Abrir la orden y recibir la unidad', async () => {
    const p = asesor.p;
    Object.assign(R, await recibir(p, s.unidad, '1500'));
    await foto(p, 'E1-recibida');
    await anotar(1);
  });

  // ---------------------------------------------------------------- 2. Diagnóstico.
  await paso('2. Asignar el diagnóstico (jefe) y registrar el hallazgo (mecánico)', async () => {
    await abrirOrden(jefe.p, R.folio);
    await asignar(jefe.p, 'diagnostico');
    const m = mec.p;
    await abrirOrden(m, R.folio);
    await pestana(m, 'Diagnóstico');
    await m.locator('[data-agregar-hallazgo]').click();
    await m.locator('[data-formulario-hallazgo]').waitFor();
    await m.locator('[data-descripcion]').fill('Balata trasera gastada');
    await m.getByRole('radio', { name: 'Alta' }).click();
    await m.getByRole('radio', { name: 'Necesario' }).click();
    await m.locator('[data-guardar-hallazgo]').click();
    await m.locator('[data-hallazgo]').first().waitFor();
    await foto(m, 'E2-hallazgo');
    await anotar(2);
  });

  // ---------------------------------------------------------------- 3. Presupuesto 1 × S y 4 × R.
  await paso('3. Enviar el presupuesto: 1 × S y 4 × R por 2,088.00', async () => {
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
    await agregar('Mano de obra', s.servicio.codigo, 1, s.servicio.descripcion);
    await agregar('Refacción', pieza.codigo, pieza.pide);
    await p.locator('[data-total]').waitFor();
    await foto(p, 'E3-presupuesto');
    R.presupuestoPantalla = limpio(await p.locator('[data-total]').innerText());
    await p.locator('[data-presentar]').click();
    await p.locator('[data-autorizar]').waitFor();
    await anotar(3);
  });

  // ---------------------------------------------------------------- 4. El cliente autoriza todo: se reserva lo que hay.
  await paso('4. Registrar la autorización de todo (se reservan las 3 que hay)', async () => {
    const p = asesor.p;
    await p.locator('[data-autorizar]').click();
    await p.locator('[data-autorizacion]').waitFor();
    const todas = p.locator('[data-autorizacion] [data-autoriza]');
    for (let i = 0; i < (await todas.count()); i++) await todas.nth(i).check();
    await p.getByLabel('Nombre de quien autoriza').fill('Persona Ficticia Cliente');
    await p.getByRole('radio', { name: 'Teléfono' }).click();
    await p
      .locator('[data-autorizacion] [data-observaciones]')
      .fill('El cliente autorizó todo por teléfono');
    await p.locator('[data-total]:not(:has-text("Calculando"))').first().waitFor();
    await p.locator('[data-registrar]').click();
    await p.locator('[data-resultado]').waitFor();
    await foto(p, 'E4-autorizada');
    await p.locator('[data-resultado] [data-cerrar]').click();
    await anotar(4);
  });

  // ---------------------------------------------------------------- 5. Asignar mecánico y bahía; comenzar S.
  await paso('5. Asignar mecánico y bahía, crear la actividad de S y comenzarla', async () => {
    const p = jefe.p;
    await abrirOrden(p, R.folio);
    await asignar(p, 'responsable');
    await p.locator('[data-propuesta]').first().waitFor();
    await p.locator('[data-tecnico-actividad]').first().selectOption({ index: 1 });
    await p.locator('[data-estimado]').first().fill('30');
    await p.locator('[data-crear-actividad]').first().click();
    await p.locator('[data-actividad]').first().waitFor();
    await p.locator('[data-cerrar-asignacion]').click();
    await pestana(p, 'Trabajo');
    await p.locator('[data-solicitar-todo]').click();
    await p.locator('[data-refacciones] [data-hecho]').waitFor();

    const m = mec.p;
    const t = await trabajoDeS(m, s.servicio.descripcion);
    await t.locator('[data-comenzar]').click();
    await t.locator('[data-terminar]').waitFor();
    R.actividadEnCurso = true;
    await foto(m, 'E5-comenzada');
    await anotar(5);
  });

  // ---------------------------------------------------------------- 6 y 7. Entregar 2 y luego 1.
  await paso('6. Entregar 2 al mecánico', async () => {
    await entregar(almacen.p, pieza.codigo, 2, 'E6-entregar-2');
    await anotar(6);
  });
  await paso('7. Entregar 1 (la reserva queda consumida)', async () => {
    await entregar(almacen.p, pieza.codigo, 1, 'E7-entregar-1');
    await anotar(7);
  });

  // ---------------------------------------------------------------- 8. La cuarta: 422 y nada cambia.
  await paso(
    '8. Intentar entregar la cuarta: el servidor responde 422 y la pantalla lo dice',
    async () => {
      const a = almacen.p;
      const panel = await panelDeEntrega(a, pieza.codigo, 1);
      // El navegador registra el 422 como error de consola: es el esperado de este paso.
      observado.esperadoConsola = /\b422 \(/;
      const respuesta = a.waitForResponse(
        (r) => r.request().method() === 'POST' && /\/lineas\/[^/]+\/entregas$/.test(r.url()),
      );
      await panel.locator('[data-entregar]').click();
      const r = await respuesta;
      const cuerpo = await r.json().catch(() => ({}));
      await a.locator('[data-error-envio]').waitFor();
      R.cuarta = {
        estado: r.status(),
        codigo: cuerpo.codigo ?? null,
        mensaje: limpio(String(cuerpo.mensaje ?? '')),
        pantalla: limpio(await a.locator('[data-error-envio]').innerText()),
      };
      await foto(a, 'E8-cuarta-422');
      observado.esperadoConsola = null;
      await panel.locator('[data-cerrar-entrega]').click();
      await anotar(8);
    },
  );

  // ---------------------------------------------------------------- 9. Una venía defectuosa: al no vendible, con reposición.
  await paso('9. Devolver 1 dañada al no vendible, con reposición', async () => {
    const p = jefe.p;
    await abrirOrden(p, R.folio);
    await pestana(p, 'Trabajo');
    await p.locator('[data-refaccion] [data-devolver]').first().click();
    const f = p.locator('form:has(#devolucion-cantidad)');
    await f.waitFor();
    // La entrega de 1 (paso 7), si se distingue; si no, la primera.
    const deUna = f.locator('label.opcion').filter({ hasText: /se pueden devolver 1\b/ });
    if (await deUna.count()) await deUna.first().locator('input[name="entrega-original"]').check();
    else await f.locator('input[name="entrega-original"]').first().check();
    await f.locator('[data-cantidad]').fill('1');
    await f.locator('[data-motivo]').selectOption('danada');
    await f.locator('input[name="condicion"][value="noVendible"]').check();
    await f.locator('input[name="reponer"][value="si"]').check();
    await f.locator('[data-tecnico]').selectOption({ index: 1 });
    await f.locator('[data-nota]').fill('Venía defectuosa');
    await foto(p, 'E9-devolver');
    await f.locator('[data-confirmar-devolucion]').click();
    // Si el servidor no sabe a qué almacén no vendible va, la pantalla lo pide: se elige y se confirma otra vez.
    const hecho = p.locator('[data-refacciones] [data-hecho]');
    const pide = f.locator('[data-almacen]');
    await hecho.or(pide).first().waitFor();
    R.devolucion = { pidioAlmacen: await pide.isVisible() };
    if (R.devolucion.pidioAlmacen) {
      await pide.selectOption({ label: s.noVendibleNombre });
      await f.locator('[data-confirmar-devolucion]').click();
      await hecho.waitFor();
    }
    R.devolucion.hecha = true;
    await anotar(9);
  });

  // ---------------------------------------------------------------- 10. Compras recibe 5 (por la API de COM).
  await paso('10. Compras recibe 5 R (compra y recepción completa por la API de COM)', async () => {
    const compraId = crypto.randomUUID();
    const lineaId = crypto.randomUUID();
    R.compra = {
      compra: await publicar('/com/compras', {
        compraId,
        proveedorId: s.proveedorId,
        documentoProveedor: 'FAC-' + compraId.slice(-6),
        almacenId: s.almacenId,
        lineas: [
          { lineaId, conceptoId: s.piezaId, cantidad: pieza.compra, costoUnitario: pieza.costo },
        ],
      }),
    };
    R.compra.recepcion = await publicar(`/com/compras/${compraId}/recepciones`, {
      recepcionId: crypto.randomUUID(),
      lineas: [
        {
          recepcionLineaId: crypto.randomUUID(),
          compraLineaId: lineaId,
          cantidadRecibida: pieza.compra,
          cantidadDanada: 0,
        },
      ],
    });
    await anotar(10);
  });

  // ---------------------------------------------------------------- 11. La tarea completa la reserva (o «Completar reservas»).
  await paso('11. Se completa la reserva: toma 2 y la orden sale de la espera', async () => {
    // La tarea `tal.completar_reservas` corre cada 60 s en el servidor: se le dan 70 s; si no llegó, el jefe pulsa «Completar reservas».
    const limite = Date.now() + 70_000;
    while (Date.now() < limite) {
      if (Number((await saldo(s.almacenId)).reservado ?? 0) >= 2) break;
      await new Promise((f) => setTimeout(f, 3000));
    }
    if (Number((await saldo(s.almacenId)).reservado ?? 0) >= 2) R.completadoPor = 'tarea';
    else {
      const p = jefe.p;
      await abrirOrden(p, R.folio);
      await pestana(p, 'Trabajo');
      await p.locator('[data-completar]').click();
      await p.locator('[data-refacciones] [data-hecho]').waitFor();
      await foto(p, 'E11-completar-reservas');
      R.completadoPor = 'botón';
    }
    await anotar(11);
  });

  // ---------------------------------------------------------------- 12. Entregar 2.
  await paso('12. Entregar las 2 que faltan', async () => {
    await entregar(almacen.p, pieza.codigo, 2, 'E12-entregar-2');
    await anotar(12);
  });

  // ---------------------------------------------------------------- 13 y 14. Terminar S y el trabajo; calidad pasa.
  await paso('13. Terminar S (mecánico) y terminar el trabajo (jefe)', async () => {
    const m = mec.p;
    const t = await trabajoDeS(m, s.servicio.descripcion);
    await t.locator('[data-terminar]').click();
    await t.locator('[data-panel]').waitFor();
    await t.locator('[data-hecho-si]').check();
    await t.locator('[data-panel] [data-guardar]').click();
    await m.locator('[data-hecho]').first().waitFor();
    const p = jefe.p;
    await abrirOrden(p, R.folio);
    await p.locator('[data-accion="terminarTrabajo"]').click();
    await p.locator('[data-trabajo-terminado]').waitFor();
    await anotar(13);
  });
  await paso('14. Calidad pasa', async () => {
    const p = jefe.p;
    await p.locator('[data-accion="registrarCalidad"]').click();
    await p.locator('app-taller-calidad [data-observaciones]').fill('Prueba de manejo sin ruido');
    await p.locator('app-taller-calidad [data-pasa]').click();
    await p.locator('app-taller-calidad [data-hecho]').waitFor();
    await foto(p, 'E14-calidad');
    await anotar(14);
  });

  // ---------------------------------------------------------------- 15. Cierre técnico: un documento por 2,088.00.
  await paso('15. Cierre técnico: un documento por 2,088.00', async () => {
    const p = jefe.p;
    await abrirOrden(p, R.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-total]').first().waitFor();
    R.cierrePantalla = limpio(await p.locator('[data-total]').first().innerText());
    const respuesta = p.waitForResponse(
      (r) => r.request().method() === 'POST' && /\/cerrar$/.test(r.url()),
    );
    await p.locator('[data-cerrar]').click();
    const cuerpo = await (await respuesta).json().catch(() => ({}));
    R.cierre = {
      id: cuerpo.documento?.id ?? null,
      total: cuerpo.documento?.total ?? null,
      saldoPorPagar: cuerpo.documento?.saldoPorPagar ?? null,
    };
    await p.locator('[data-cerrada]').waitFor();
    await foto(p, 'E15-cerrada');
    await anotar(15);
  });

  // ---------------------------------------------------------------- 16. Cobrar en caja.
  await paso('16. Cobrar el documento en caja (sin mover inventario)', async () => {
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
    await p
      .getByRole('button', { name: /^Cobrar / })
      .first()
      .click();
    await p.locator('app-cobro-dialogo [data-total] strong').waitFor();
    R.cobroPantalla = limpio(await p.locator('app-cobro-dialogo [data-total] strong').innerText());
    await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    await foto(p, 'E16-cobrado');
    await p.locator('.cobro [data-nueva-venta]').click();
    await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
    await anotar(16);
  });

  // ---------------------------------------------------------------- 17. Entregar la unidad.
  await paso('17. Entregar la unidad', async () => {
    const p = asesor.p;
    await abrirOrden(p, R.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-lectura]').fill('1600');
    await p.locator('[data-recibio]').fill('Persona Ficticia Recibe');
    await p.getByRole('radio', { name: 'No firma: motivo' }).click();
    await p.locator('[data-motivo]').fill('Firmó en papel');
    await p.locator('[data-entregar]').click();
    await p.locator('[data-entregada]').waitFor();
    await foto(p, 'E17-entregada');
    await anotar(17);
  });

  // ================================================================ §14.2 (IT-1205), con las mismas personas y la misma caja.
  await recorrerE142({ s, leer, asesor, jefe, mec, almacen, cajero, datos: R });

  // ================================================================ §14.3 (IT-1231), con las mismas personas y la misma caja.
  await recorrerE143({ s, leer, publicar, asesor, jefe, almacen, cajero, datos: R });
}

// ==================================================================================================================================
// §14.2 (IT-1205; SPEC-TAL-004 §14.2; CP-TAL-60 y CP-TAL-67): orden con anticipo, pieza sustituida por una que cuesta más y ampliación.

const cts = (n) => Math.round(Number(n) * 100);
/** «1624.00» -> «1,624.00», como lo enseña la pantalla. */
const conComas = (t) =>
  Number(t).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** Una línea del presupuesto en borrador: tipo, el concepto exacto por su código, cantidad y, si se da, la descripción. */
async function agregarLinea(p, tipo, codigo, cantidad, descripcion) {
  await p.locator('[data-agregar-linea]').click();
  const f = p.locator('[data-formulario-linea]');
  await f.waitFor();
  await p.getByRole('radio', { name: tipo, exact: true }).click();
  await f.locator('[data-buscar]').fill(codigo);
  await f.locator('[data-buscar]').press('Enter');
  await f
    .locator('[data-resultado]')
    .filter({ hasText: `${codigo} ·` })
    .first()
    .click();
  if (descripcion) await p.getByLabel('Descripción').fill(descripcion);
  await p.getByLabel('Cantidad', { exact: true }).fill(String(cantidad));
  await f.locator('[data-guardar-linea]').click();
  await f.waitFor({ state: 'detached' });
}

/** En la pestaña Presupuesto, el total de la versión en pantalla cuando ya llegó el esperado (si no llega en 10 s, el que haya). */
async function totalDelPresupuesto(p, esperado) {
  await p
    .locator('[data-total]')
    .filter({ hasText: esperado })
    .waitFor({ timeout: 10_000 })
    .catch(() => {});
  return limpio(await p.locator('[data-total]').innerText());
}

/** Con la versión enviada a la vista: «Autorización del cliente», todo autorizado por teléfono, y cerrar el resultado. */
async function autorizarTodo(p, captura) {
  await p.locator('[data-autorizar]').click();
  await p.locator('[data-autorizacion]').waitFor();
  const todas = p.locator('[data-autorizacion] [data-autoriza]');
  for (let i = 0; i < (await todas.count()); i++) await todas.nth(i).check();
  await p.getByLabel('Nombre de quien autoriza').fill('Persona Ficticia Cliente');
  await p.getByRole('radio', { name: 'Teléfono' }).click();
  await p
    .locator('[data-autorizacion] [data-observaciones]')
    .fill('El cliente autorizó todo por teléfono');
  await p.locator('[data-total]:not(:has-text("Calculando"))').first().waitFor();
  await p.locator('[data-registrar]').click();
  await p.locator('[data-resultado]').waitFor();
  await foto(p, captura);
  await p.locator('[data-resultado] [data-cerrar]').click();
}

/** En el panel de asignación ya abierto: la actividad de la primera mano de obra propuesta, con el técnico y 30 minutos. */
async function crearActividad(p) {
  const propuesta = p.locator('[data-propuesta]').first();
  await propuesta.waitFor();
  await propuesta.locator('[data-tecnico-actividad]').selectOption({ index: 1 });
  await propuesta.locator('[data-estimado]').fill('30');
  await propuesta.locator('[data-crear-actividad]').click();
  await p.locator('[data-propuesta]').first().waitFor({ state: 'detached' });
}

/** Mis trabajos (mecánico): termina la actividad con la descripción dada, con la línea hecha. */
async function terminarActividad(m, descripcion) {
  const t = await trabajoDeS(m, descripcion);
  await t.locator('[data-terminar]').click();
  await t.locator('[data-panel]').waitFor();
  await t.locator('[data-hecho-si]').check();
  await t.locator('[data-panel] [data-guardar]').click();
  await m.locator('[data-hecho]').first().waitFor();
}

/** Caja > Mi turno: si no hay turno abierto lo abre (en la corrida completa ya lo abrió el paso 16 de §14.1). */
async function turnoAbierto(p) {
  await irA(p, 'Caja', 'Mi turno');
  const abierto = p.locator('[data-turno-abierto]');
  const abrir = p.getByRole('button', { name: 'Abrir turno' });
  await abierto.or(abrir).first().waitFor();
  if (await abierto.isVisible()) return;
  await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
  await p.getByRole('option', { name: /C1/ }).click();
  await p.getByLabel('Fondo inicial').fill('500');
  await abrir.click();
  await abierto.waitFor();
}

/** En el diálogo de cobro ya abierto: lee el importe, paga en efectivo exacto (Enter) y cierra. */
async function cobrarEnEfectivo(p, captura) {
  await p.locator('app-cobro-dialogo [data-total] strong').waitFor();
  const total = limpio(await p.locator('app-cobro-dialogo [data-total] strong').innerText());
  await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
  await p.locator('.cobro [data-registrado]').waitFor();
  await foto(p, captura);
  await p.locator('.cobro [data-nueva-venta]').click();
  await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
  return total;
}

/**
 * Caja (cajero): Ventas › Anticipos › Recibir, el cliente, el importe y la orden buscada por su folio, cobrado en efectivo exacto. Da el texto
 * de la orden elegida (con su insignia) y el importe del cobro en pantalla. Lo comparten §14.2 (paso 2) y §14.3 (paso 2).
 */
async function recibirAnticipo(p, folio, importe, captura) {
  await turnoAbierto(p);
  await irA(p, 'Ventas', 'Anticipos');
  await p.locator('[data-recibir]').click();
  const r = p.locator('app-anticipo-recibir');
  await r.locator('[data-elegir-cliente]').click();
  await p.getByLabel('Buscar cliente').fill('Transportes');
  await p.waitForTimeout(900); // la búsqueda espera a que se deje de escribir
  await p.getByRole('button', { name: /Elegir a Transportes/ }).click();
  await r.locator('[data-cliente]', { hasText: 'Transportes' }).waitFor();
  await r.getByLabel('Importe del anticipo').fill(importe);
  await r.getByLabel('Folio de la orden de taller (opcional)').fill(folio);
  await r.locator('[data-buscar-orden]').click();
  await r.locator(`[data-orden="${folio}"]`).click();
  await r.locator('[data-orden-elegida]').waitFor();
  const anticipo = { ordenElegida: limpio(await r.locator('[data-orden-elegida]').innerText()) };
  await foto(p, `${captura}-orden`);
  await r.locator('[data-continuar]').click();
  anticipo.cobroPantalla = await cobrarEnEfectivo(p, `${captura}-cobrado`);
  return anticipo;
}

async function recorrerE142({ s, leer, asesor, jefe, mec, almacen, cajero, datos }) {
  const e2 = s.e142;
  const E = (datos.e142 = { pasos: [] });
  const cod = e2.codigos;
  const piezas = ['F', 'H', 'P'];

  /** Lo que la tabla de §14.2 pide tras el paso `n`, leído de la API con el administrador. */
  const anotar = async (n) => {
    const o = await leer(`/tal/ordenes/${E.ordenId}`);
    const lineas = (await leer(`/tal/ordenes/${E.ordenId}/lineas`)).elementos ?? [];
    const linea = (k) => {
      const l = lineas.find((x) => x.codigo === cod[k]);
      return l
        ? {
            lineaId: l.lineaId,
            estado: l.estado,
            sustituyeAId: l.sustituyeAId ?? null,
            autorizada: l.autorizada,
            consumida: l.consumida,
            noRequerida: l.noRequerida,
            reservada: l.reservada,
            porSurtir: l.porSurtir,
            cobrada: l.cobrada,
          }
        : null;
    };
    const pz = {};
    let movimientos = 0;
    let movimientosTodos = 0;
    for (const k of piezas) {
      const v =
        (await leer(`/inv/saldos?conceptoId=${e2.ids[k]}&almacenId=${s.almacenId}`)).datos?.[0] ??
        {};
      pz[k] = [Number(v.existencia ?? 0), Number(v.reservado ?? 0)];
      const m =
        (
          await leer(
            `/inv/movimientos?conceptoId=${e2.ids[k]}&almacenId=${s.almacenId}&pagina=1&tamano=50`,
          )
        ).datos ?? [];
      movimientos += m.filter((x) => String(x.origen?.tipo ?? '').startsWith('tal')).length;
      movimientosTodos += m.length;
    }
    const docs = await leer('/ven/documentos?pagina=1&tamano=50');
    // Dinero recibido: lo que entró como anticipo (menos lo devuelto) más lo cobrado del documento que no vino del anticipo.
    const ants =
      (await leer(`/ven/anticipos?origenTipo=tal.orden&origenId=${E.ordenId}&pagina=1&tamano=50`))
        .datos ?? [];
    const sumaA = (campo) => ants.reduce((t, a) => t + cts(a[campo] ?? 0), 0);
    const anticipo = {
      cuantos: ants.length,
      importe: sumaA('importe'),
      aplicado: sumaA('aplicado'),
      devuelto: sumaA('devuelto'),
      saldo: sumaA('saldo'),
    };
    let delDocumento = 0;
    if (E.cierre?.id) {
      const d = await leer(`/ven/documentos/${E.cierre.id}`);
      delDocumento = cts(d.total) - cts(d.saldoPorPagar) - anticipo.aplicado;
    }
    E.pasos.push({
      paso: n,
      estado: o.estado ?? null,
      version: o.version ?? null,
      complementarioPendiente: o.complementarioPendiente ?? null,
      piezas: pz,
      lineas: { F: linea('F'), H: linea('H'), P: linea('P') },
      movimientos,
      movimientosTodos,
      documentos: docs.total ?? docs.datos?.length ?? null,
      anticipo,
      dinero: anticipo.importe - anticipo.devuelto + delDocumento,
    });
  };

  // ---------------------------------------------------------------- 0. Recepción y presupuesto 1 (antes de la tabla).
  await paso(
    '14.2 · 0. Recibir la unidad y enviar el presupuesto 1: 1 × S y 2 × F por 1,624.00',
    async () => {
      const docs = await leer('/ven/documentos?pagina=1&tamano=50');
      E.documentosAntes = docs.total ?? docs.datos?.length ?? null;
      const p = asesor.p;
      Object.assign(E, await recibir(p, e2.unidad, '2500'));
      await abrirOrden(p, E.folio);
      await pestana(p, 'Presupuesto');
      await p.locator('[data-crear]').click();
      await agregarLinea(p, 'Mano de obra', cod.S, 1, e2.descripciones.S);
      await agregarLinea(p, 'Refacción', cod.F, e2.pide.F);
      E.presupuestoPantalla = await totalDelPresupuesto(p, conComas(e2.presupuesto1));
      await foto(p, 'E142-0-presupuesto');
      await p.locator('[data-presentar]').click();
      await p.locator('[data-autorizar]').waitFor();
    },
  );

  // ---------------------------------------------------------------- 1. Autoriza el presupuesto 1.
  await paso('14.2 · 1. El cliente autoriza el presupuesto 1 (se reserva la única F)', async () => {
    await autorizarTodo(asesor.p, 'E142-1-autorizada');
    await anotar(1);
  });

  // ---------------------------------------------------------------- 2. Anticipo en caja, buscando la orden por folio.
  await paso('14.2 · 2. La caja recibe un anticipo de 1,000.00 a nombre de la orden', async () => {
    E.anticipo = await recibirAnticipo(cajero.p, E.folio, e2.anticipo, 'E142-2-anticipo');
    await anotar(2);
  });

  // ---------------------------------------------------------------- 3. Entregar 1 × F; comenzar S.
  await paso('14.2 · 3. Entregar 1 × F y comenzar S', async () => {
    // Surtido solo ofrece como «Técnico que recibe» a los técnicos con asignación vigente (surtido.ts, `tecnicos`):
    // primero se asigna al responsable y luego se entrega.
    const p = jefe.p;
    await abrirOrden(p, E.folio);
    await asignar(p, 'responsable');
    await crearActividad(p);
    await p.locator('[data-cerrar-asignacion]').click();
    await entregar(almacen.p, cod.F, 1, 'E142-3-entregar-F');
    const t = await trabajoDeS(mec.p, e2.descripciones.S);
    await t.locator('[data-comenzar]').click();
    await t.locator('[data-terminar]').waitFor();
    E.actividadEnCurso = true;
    await foto(mec.p, 'E142-3-comenzada');
    await anotar(3);
  });

  // ---------------------------------------------------------------- 4. Sustituir la F que falta por H.
  await paso(
    '14.2 · 4. Sustituir la F que falta por H (cuesta más: propuesta en un complementario)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, E.folio);
      await pestana(p, 'Trabajo');
      await p
        .locator('[data-refaccion]')
        .filter({ hasText: cod.F })
        .locator('[data-sustituir]')
        .click();
      const f = p.locator('[data-formulario-sustitucion]');
      await f.waitFor();
      await f.locator('[data-buscar-concepto]').fill(cod.H);
      await f.locator('[data-buscar-concepto]').press('Enter');
      await f
        .locator('[data-resultado]')
        .filter({ hasText: `${cod.H} ·` })
        .first()
        .click();
      await f.locator('[data-elegido]').waitFor();
      await f.locator('[data-cantidad]').fill('1');
      await f.locator('[data-motivo]').fill('La segunda F no llega');
      await foto(p, 'E142-4-sustituir');
      const respuesta = p.waitForResponse(
        (x) => x.request().method() === 'POST' && /\/sustituir$/.test(x.url()),
      );
      await f.locator('[data-confirmar-sustitucion]').click();
      const r = await respuesta;
      const cuerpo = await r.json().catch(() => ({}));
      E.sustitucion = {
        estado: r.status(),
        hereda: cuerpo.heredaAutorizacion ?? null,
        estadoLinea: cuerpo.lineaNueva?.estado ?? null,
        lineaNueva: cuerpo.lineaNueva?.id ?? null,
      };
      await p.locator('[data-refacciones] [data-hecho]').waitFor();
      // El aviso en la ficha (otra vez abierta) y en la tarjeta del tablero.
      await abrirOrden(p, E.folio);
      await p.locator('[data-complementario]').waitFor();
      E.avisoFicha = limpio(await p.locator('[data-complementario]').innerText());
      await foto(p, 'E142-4-aviso-ficha');
      await irA(p, 'Taller', 'Tablero');
      const tarjeta = p.locator('[data-tarjeta]').filter({ hasText: E.folio }).first();
      await tarjeta.waitFor();
      await tarjeta
        .getByText('Trabajo adicional por autorizar')
        .waitFor({ timeout: 15_000 })
        .catch(() => {});
      E.avisoTablero = limpio(await tarjeta.innerText());
      await foto(p, 'E142-4-aviso-tablero');
      await anotar(4);
    },
  );

  // ---------------------------------------------------------------- 5. Ampliación en el mismo complementario, y enviarlo.
  await paso(
    '14.2 · 5. Ampliar el complementario con S2 y 2 × P y enviarlo por 928.00',
    async () => {
      const p = asesor.p;
      await abrirOrden(p, E.folio);
      await pestana(p, 'Presupuesto');
      await p.getByRole('heading', { name: /^Versión 2 · complementario/ }).waitFor();
      await agregarLinea(p, 'Mano de obra', cod.S2, 1, e2.descripciones.S2);
      await agregarLinea(p, 'Refacción', cod.P, e2.pide.P);
      E.complementarioPantalla = await totalDelPresupuesto(p, conComas(e2.complementario));
      await foto(p, 'E142-5-complementario');
      await p.locator('[data-presentar]').click();
      await p.locator('[data-autorizar]').waitFor();
      await anotar(5);
    },
  );

  // ---------------------------------------------------------------- 6. El cliente autoriza el complementario.
  await paso('14.2 · 6. El cliente autoriza el complementario (F: 1 no requerida)', async () => {
    await autorizarTodo(asesor.p, 'E142-6-autorizado');
    await anotar(6);
  });

  // ---------------------------------------------------------------- 7. Entregar 1 × H y 2 × P.
  await paso('14.2 · 7. Entregar 1 × H y 2 × P', async () => {
    await entregar(almacen.p, cod.H, 1, 'E142-7-entregar-H');
    await entregar(almacen.p, cod.P, e2.pide.P, 'E142-7-entregar-P');
    await anotar(7);
  });

  // ---------------------------------------------------------------- 8. Sobró 1 × P: devolver sin reposición.
  await paso('14.2 · 8. Devolver 1 × P que sobró, sin reposición', async () => {
    const p = jefe.p;
    await abrirOrden(p, E.folio);
    await pestana(p, 'Trabajo');
    await p
      .locator('[data-refaccion]')
      .filter({ hasText: cod.P })
      .locator('[data-devolver]')
      .click();
    const f = p.locator('form:has(#devolucion-cantidad)');
    await f.waitFor();
    await f.locator('input[name="entrega-original"]').first().check();
    await f.locator('[data-cantidad]').fill('1');
    await f.locator('[data-motivo]').selectOption('sobrante');
    await f.locator('input[name="condicion"][value="vendible"]').check();
    await f.locator('input[name="reponer"][value="no"]').check();
    await f.locator('[data-tecnico]').selectOption({ index: 1 });
    await f.locator('[data-nota]').fill('Sobró una pastilla');
    E.devolucion = {
      reponer: await f.locator('input[name="reponer"]:checked').getAttribute('value'),
    };
    await foto(p, 'E142-8-devolver');
    await f.locator('[data-confirmar-devolucion]').click();
    await p.locator('[data-refacciones] [data-hecho]').waitFor();
    await anotar(8);
  });

  // ---------------------------------------------------------------- 9. Terminar S, S2 y el trabajo; calidad pasa.
  await paso(
    '14.2 · 9. Terminar S y S2 (mecánico), terminar el trabajo y calidad pasa (jefe)',
    async () => {
      await terminarActividad(mec.p, e2.descripciones.S);
      const p = jefe.p;
      await abrirOrden(p, E.folio);
      await p.locator('[data-accion="asignar"]').click();
      await p.locator('[data-asignacion]').waitFor();
      await crearActividad(p);
      await p.locator('[data-cerrar-asignacion]').click();
      const t = await trabajoDeS(mec.p, e2.descripciones.S2);
      await t.locator('[data-comenzar]').click();
      await t.locator('[data-terminar]').waitFor();
      await terminarActividad(mec.p, e2.descripciones.S2);
      E.actividadesTerminadas = 2;
      await abrirOrden(p, E.folio);
      await p.locator('[data-accion="terminarTrabajo"]').click();
      await p.locator('[data-trabajo-terminado]').waitFor();
      await p.locator('[data-accion="registrarCalidad"]').click();
      await p.locator('app-taller-calidad [data-observaciones]').fill('Prueba de manejo sin ruido');
      await p.locator('app-taller-calidad [data-pasa]').click();
      await p.locator('app-taller-calidad [data-hecho]').waitFor();
      await foto(p, 'E142-9-calidad');
      await anotar(9);
    },
  );

  // ---------------------------------------------------------------- 10. Cierre: 2,030.00 con el anticipo aplicado.
  await paso(
    '14.2 · 10. Cierre: un documento por 2,030.00, anticipo aplicado, por pagar 1,030.00',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, E.folio);
      await pestana(p, 'Entrega');
      await p.locator('[data-total]').first().waitFor();
      await p.locator('[data-por-pagar]').waitFor();
      E.cierrePantalla = limpio(await p.locator('[data-total]').first().innerText());
      E.porPagarPantalla = limpio(await p.locator('[data-por-pagar]').innerText());
      await foto(p, 'E142-10-condiciones');
      const respuesta = p.waitForResponse(
        (x) => x.request().method() === 'POST' && /\/cerrar$/.test(x.url()),
      );
      await p.locator('[data-cerrar]').click();
      const cuerpo = await (await respuesta).json().catch(() => ({}));
      E.cierre = {
        id: cuerpo.documento?.id ?? null,
        folio: cuerpo.documento?.folio ?? null,
        total: cuerpo.documento?.total ?? null,
        saldoPorPagar: cuerpo.documento?.saldoPorPagar ?? null,
        anticipoAplicado: (cuerpo.anticiposAplicados ?? []).reduce(
          (t, a) => t + Number(a.importe ?? 0),
          0,
        ),
      };
      await p.locator('[data-cerrada]').waitFor();
      await foto(p, 'E142-10-cerrada');
      await anotar(10);
    },
  );

  // ---------------------------------------------------------------- 11. Cobrar el resto.
  await paso(
    '14.2 · 11. Cobrar en caja los 1,030.00 que faltan (sin mover inventario)',
    async () => {
      const p = cajero.p;
      await turnoAbierto(p);
      await irA(p, 'Caja', 'Pendientes de cobro');
      const boton = E.cierre?.folio
        ? p.getByRole('button', { name: `Cobrar ${E.cierre.folio}`, exact: true })
        : p.getByRole('button', { name: /^Cobrar / }).first();
      await boton.click();
      // El anticipo ya se aplicó en el cierre: si la caja ofrece anticipos, el paso no sigue (se anota para la comprobación).
      const cobro = p.locator('app-cobro-dialogo [data-total] strong');
      const ofrece = p.locator('app-aplicar-anticipo-dialogo');
      await cobro.or(ofrece).first().waitFor();
      E.ofrecioAnticipos = await ofrece.isVisible();
      if (E.ofrecioAnticipos)
        throw new Error('La caja ofreció aplicar un anticipo que ya se aplicó en el cierre.');
      E.cobroPantalla = await cobrarEnEfectivo(p, 'E142-11-cobrado');
      await anotar(11);
    },
  );

  // ---------------------------------------------------------------- 12. Entregar la unidad.
  await paso('14.2 · 12. Entregar la unidad', async () => {
    const p = asesor.p;
    await abrirOrden(p, E.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-lectura]').fill('2600');
    await p.locator('[data-recibio]').fill('Persona Ficticia Recibe');
    await p.getByRole('radio', { name: 'No firma: motivo' }).click();
    await p.locator('[data-motivo]').fill('Firmó en papel');
    await p.locator('[data-entregar]').click();
    await p.locator('[data-entregada]').waitFor();
    await foto(p, 'E142-12-entregada');
    await anotar(12);
  });
}

// ==================================================================================================================================
// §14.3 (IT-1231; SPEC-TAL-004 §14.3; SPEC-TAL-001 «Cancelar»; BR-TAL-017): orden cancelada con piezas ya entregadas y el anticipo devuelto.

/**
 * En la ficha (jefe): «Cancelar» con el motivo y la respuesta del servidor. Si rechaza (422), se leen su código, su mensaje, lo que la
 * pantalla enseña y se cierra el panel con «No cancelar»; si acepta, el aviso de cancelada de la ficha.
 */
async function intentarCancelar(p, folio, motivo, captura) {
  await abrirOrden(p, folio);
  await p.locator('[data-accion="cancelar"]').click();
  const f = p.locator('[data-formulario-cancelacion]');
  await f.waitFor();
  await f.locator('[data-motivo]').fill(motivo);
  // El navegador registra el 422 como error de consola: es el esperado de los pasos 5 y 8.
  observado.esperadoConsola = /\b422 \(/;
  const respuesta = p.waitForResponse(
    (r) => r.request().method() === 'POST' && /\/ordenes\/[^/]+\/cancelar$/.test(r.url()),
  );
  await f.locator('[data-confirmar-cancelacion]').click();
  const r = await respuesta;
  const cuerpo = await r.json().catch(() => ({}));
  const x = { estado: r.status(), codigo: cuerpo.codigo ?? null, motivo };
  if (r.status() === 422) {
    await p.locator('[data-error-cancelacion]').waitFor();
    x.mensaje = limpio(String(cuerpo.mensaje ?? ''));
    x.pantalla = limpio(await p.locator('[data-error-cancelacion]').innerText());
    x.lineas = (cuerpo.lineas ?? []).map((l) => ({
      codigo: l.codigo,
      consumida: l.consumida,
      sinClasificar: l.sinClasificar,
    }));
    x.folios = cuerpo.folios ?? [];
    const sin = p.locator('[data-sin-clasificar]');
    if (await sin.count()) x.sinClasificar = limpio(await sin.innerText());
    const ant = p.locator('[data-anticipos]');
    if (await ant.count()) x.anticiposPantalla = limpio(await ant.innerText());
    await foto(p, captura);
    observado.esperadoConsola = null;
    await f.locator('[data-cerrar-cancelacion]').click();
    await f.waitFor({ state: 'detached' });
  } else {
    observado.esperadoConsola = null;
    await p.locator('[data-cancelacion]').waitFor();
    x.pantalla = limpio(await p.locator('[data-cancelacion]').innerText());
    await foto(p, captura);
  }
  return x;
}

async function recorrerE143({ s, leer, publicar, asesor, jefe, almacen, cajero, datos }) {
  const e3 = s.e143;
  const E = (datos.e143 = { pasos: [] });
  const cod = e3.codigos;
  const piezas = ['R', 'Q'];
  const saldoDe = async (k) =>
    (await leer(`/inv/saldos?conceptoId=${e3.ids[k]}&almacenId=${s.almacenId}`)).datos?.[0] ?? {};

  /** Lo que la tabla de §14.3 pide tras el paso `n`, leído de la API con el administrador. */
  const anotar = async (n) => {
    const o = await leer(`/tal/ordenes/${E.ordenId}`);
    const lineas = (await leer(`/tal/ordenes/${E.ordenId}/lineas`)).elementos ?? [];
    const linea = (k) => {
      const l = lineas.find((x) => x.codigo === cod[k]);
      return l
        ? {
            lineaId: l.lineaId,
            estado: l.estado,
            autorizada: l.autorizada,
            consumida: l.consumida,
            noRequerida: l.noRequerida,
            reservada: l.reservada,
            porSurtir: l.porSurtir,
            cobrada: l.cobrada,
          }
        : null;
    };
    const pz = {};
    let movimientos = 0;
    let movimientosTodos = 0;
    for (const k of piezas) {
      const v = await saldoDe(k);
      pz[k] = [Number(v.existencia ?? 0), Number(v.reservado ?? 0)];
      const m =
        (
          await leer(
            `/inv/movimientos?conceptoId=${e3.ids[k]}&almacenId=${s.almacenId}&pagina=1&tamano=50`,
          )
        ).datos ?? [];
      movimientos += m.filter((x) => String(x.origen?.tipo ?? '').startsWith('tal')).length;
      movimientosTodos += m.length;
    }
    const docs = await leer('/ven/documentos?pagina=1&tamano=50');
    // Anticipo en poder del taller: lo recibido menos lo aplicado a documentos y lo devuelto.
    const ants =
      (await leer(`/ven/anticipos?origenTipo=tal.orden&origenId=${E.ordenId}&pagina=1&tamano=50`))
        .datos ?? [];
    const sumaA = (campo) => ants.reduce((t, a) => t + cts(a[campo] ?? 0), 0);
    const anticipo = {
      cuantos: ants.length,
      folios: ants.map((a) => a.folio),
      importe: sumaA('importe'),
      aplicado: sumaA('aplicado'),
      devuelto: sumaA('devuelto'),
      saldo: sumaA('saldo'),
    };
    anticipo.enPoder = anticipo.importe - anticipo.aplicado - anticipo.devuelto;
    E.pasos.push({
      paso: n,
      estado: o.estado ?? null,
      version: o.version ?? null,
      piezas: pz,
      lineas: { R: linea('R'), Q: linea('Q') },
      movimientos,
      movimientosTodos,
      documentos: docs.total ?? docs.datos?.length ?? null,
      anticipo,
    });
  };

  // ---------------------------------------------------------------- 0. Recepción y presupuesto (antes de la tabla).
  await paso(
    '14.3 · 0. Recibir la unidad y enviar el presupuesto: 1 × S, 3 × R y 4 × Q por 1,867.60',
    async () => {
      const docs = await leer('/ven/documentos?pagina=1&tamano=50');
      E.documentosAntes = docs.total ?? docs.datos?.length ?? null;
      const p = asesor.p;
      Object.assign(E, await recibir(p, e3.unidad, '3500'));
      await abrirOrden(p, E.folio);
      await pestana(p, 'Presupuesto');
      await p.locator('[data-crear]').click();
      await agregarLinea(p, 'Mano de obra', cod.S, 1, e3.descripcionS);
      await agregarLinea(p, 'Refacción', cod.R, e3.pide.R);
      await agregarLinea(p, 'Refacción', cod.Q, e3.pide.Q);
      E.presupuestoPantalla = await totalDelPresupuesto(p, conComas(e3.total));
      await foto(p, 'E143-0-presupuesto');
      await p.locator('[data-presentar]').click();
      await p.locator('[data-autorizar]').waitFor();
    },
  );

  // ---------------------------------------------------------------- 1. Autoriza todo; el jefe asigna responsable (sin actividad).
  await paso(
    '14.3 · 1. El cliente autoriza todo (se reservan 2 × R y 4 × Q); responsable sin actividad',
    async () => {
      await autorizarTodo(asesor.p, 'E143-1-autorizada');
      // Como IT-582: el responsable queda asignado, pero nadie crea ni comienza una actividad.
      const p = jefe.p;
      await abrirOrden(p, E.folio);
      await asignar(p, 'responsable');
      E.responsable = true;
      await p.locator('[data-cerrar-asignacion]').click();
      await pestana(p, 'Trabajo');
      await p.locator('[data-solicitar-todo]').click();
      await p.locator('[data-refacciones] [data-hecho]').waitFor();
      await foto(p, 'E143-1-responsable');
      await anotar(1);
    },
  );

  // ---------------------------------------------------------------- 2. La caja recibe el anticipo.
  await paso('14.3 · 2. La caja recibe un anticipo de 500.00 a nombre de la orden', async () => {
    E.anticipo = await recibirAnticipo(cajero.p, E.folio, e3.anticipo, 'E143-2-anticipo');
    await anotar(2);
  });

  // ---------------------------------------------------------------- 3. Entregar 2 × R y 1 × Q; nadie comienza el trabajo.
  await paso('14.3 · 3. Entregar 2 × R y 1 × Q (nadie comienza el trabajo)', async () => {
    await entregar(almacen.p, cod.R, 2, 'E143-3-entregar-R');
    await entregar(almacen.p, cod.Q, 1, 'E143-3-entregar-Q');
    await anotar(3);
  });

  // ---------------------------------------------------------------- 4. Llega 1 × R (COM) y se reserva.
  await paso(
    '14.3 · 4. Llega 1 × R (compra por la API de COM) y se reserva: la orden pasa a en proceso',
    async () => {
      const compraId = crypto.randomUUID();
      const lineaId = crypto.randomUUID();
      E.compra = {
        compra: await publicar('/com/compras', {
          compraId,
          proveedorId: s.proveedorId,
          documentoProveedor: 'FAC-' + compraId.slice(-6),
          almacenId: s.almacenId,
          lineas: [
            {
              lineaId,
              conceptoId: e3.ids.R,
              cantidad: e3.compra.cantidad,
              costoUnitario: e3.compra.costo,
            },
          ],
        }),
      };
      E.compra.recepcion = await publicar(`/com/compras/${compraId}/recepciones`, {
        recepcionId: crypto.randomUUID(),
        lineas: [
          {
            recepcionLineaId: crypto.randomUUID(),
            compraLineaId: lineaId,
            cantidadRecibida: e3.compra.cantidad,
            cantidadDanada: 0,
          },
        ],
      });
      // La tarea `tal.completar_reservas` corre cada 60 s: se le dan 70 s; si no llegó, el jefe pulsa «Completar reservas».
      const reservada = async () => Number((await saldoDe('R')).reservado ?? 0) >= 1;
      const limite = Date.now() + 70_000;
      while (Date.now() < limite && !(await reservada()))
        await new Promise((f) => setTimeout(f, 3000));
      if (await reservada()) E.completadoPor = 'tarea';
      else {
        const p = jefe.p;
        await abrirOrden(p, E.folio);
        await pestana(p, 'Trabajo');
        await p.locator('[data-completar]').click();
        await p.locator('[data-refacciones] [data-hecho]').waitFor();
        await foto(p, 'E143-4-completar-reservas');
        E.completadoPor = 'botón';
      }
      await anotar(4);
    },
  );

  // ---------------------------------------------------------------- 5. El cliente desiste: 422 BR-TAL-017.
  await paso(
    '14.3 · 5. El cliente desiste: cancelar responde 422 BR-TAL-017 (2 × R y 1 × Q sin resolver)',
    async () => {
      E.cancelar5 = await intentarCancelar(
        jefe.p,
        E.folio,
        'El cliente desiste del servicio',
        'E143-5-cancelar-422',
      );
      await anotar(5);
    },
  );

  // ---------------------------------------------------------------- 6. Devolver 2 × R sin reposición.
  await paso('14.3 · 6. Devolver 2 × R al vendible, sin reposición', async () => {
    const p = jefe.p;
    await abrirOrden(p, E.folio);
    await pestana(p, 'Trabajo');
    await p
      .locator('[data-refaccion]')
      .filter({ hasText: `${cod.R} ·` })
      .locator('[data-devolver]')
      .click();
    const f = p.locator('form:has(#devolucion-cantidad)');
    await f.waitFor();
    await f.locator('input[name="entrega-original"]').first().check();
    await f.locator('[data-cantidad]').fill('2');
    await f.locator('[data-motivo]').selectOption('sobrante');
    await f.locator('input[name="condicion"][value="vendible"]').check();
    await f.locator('input[name="reponer"][value="no"]').check();
    await f.locator('[data-tecnico]').selectOption({ index: 1 });
    await f.locator('[data-nota]').fill('El cliente desiste: regresan sin abrir');
    E.devolucion = {
      reponer: await f.locator('input[name="reponer"]:checked').getAttribute('value'),
      condicion: await f.locator('input[name="condicion"]:checked').getAttribute('value'),
    };
    await foto(p, 'E143-6-devolver');
    await f.locator('[data-confirmar-devolucion]').click();
    await p.locator('[data-refacciones] [data-hecho]').waitFor();
    await anotar(6);
  });

  // ---------------------------------------------------------------- 7. La Q no regresa: cargo interno, con autorización.
  await paso(
    '14.3 · 7. Clasificar la Q abierta como cargo interno (autoriza el supervisor)',
    async () => {
      const p = jefe.p;
      await abrirOrden(p, E.folio);
      await p.locator('[data-accion="clasificarConsumo"]').click();
      const f = p.locator('[data-formulario-clasificacion]');
      await f.waitFor();
      const fila = f.locator('[data-fila]').filter({ hasText: cod.Q }).first();
      await fila.waitFor();
      await fila.locator('[data-clasificacion]').selectOption('cargoInterno');
      await fila.locator('[data-cantidad]').fill('1');
      await fila.locator('[data-motivo-linea]').fill('Se abrió y no puede volver al almacén');
      // Las respuestas del envío y de su reenvío con la autorización.
      const respuestas = [];
      const oir = (r) => {
        if (r.request().method() === 'POST' && /\/clasificar-consumo$/.test(r.url()))
          respuestas.push(
            r.json().then(
              (c) => ({ estado: r.status(), cuerpo: c }),
              () => ({ estado: r.status(), cuerpo: {} }),
            ),
          );
      };
      p.on('response', oir);
      await foto(p, 'E143-7-clasificar');
      await f.locator('[data-confirmar-clasificacion]').click();
      const dialogo = p.locator('app-dialogo-autorizacion');
      const hecho = p.locator('app-taller-cancelacion [data-hecho]');
      await dialogo.or(hecho).first().waitFor();
      E.clasificacion = { pidioDialogo: await dialogo.isVisible() };
      if (E.clasificacion.pidioDialogo) {
        E.clasificacion.valorPantalla = limpio(
          (await dialogo
            .locator('[data-valor]')
            .innerText()
            .catch(() => '')) ?? '',
        );
        await autorizarAqui(p, s.supervisor, 'Pieza abierta: cargo interno');
        await foto(p, 'E143-7-autorizacion');
        await dialogo.locator('[data-autorizar]').click();
      }
      await hecho.waitFor();
      E.clasificacion.pantalla = limpio(await hecho.innerText());
      p.off('response', oir);
      const vistas = await Promise.all(respuestas);
      const pide = vistas.find((x) => x.estado === 428);
      const bien = vistas.find((x) => x.estado === 200);
      E.clasificacion.pide = pide
        ? {
            estado: 428,
            solicitudId: pide.cuerpo.solicitudId ?? null,
            valorSolicitado: pide.cuerpo.valorSolicitado ?? null,
          }
        : null;
      E.clasificacion.hecha = bien
        ? { estado: 200, consumos: bien.cuerpo.consumos ?? [] }
        : { estado: vistas.at(-1)?.estado ?? null };
      await foto(p, 'E143-7-clasificada');
      await p.locator('[data-cerrar-cancelacion]').click();
      await anotar(7);
    },
  );

  // ---------------------------------------------------------------- 8. Cancelar: 422 por el anticipo.
  await paso(
    '14.3 · 8. Cancelar responde 422 tal.orden.anticipo_pendiente (el anticipo tiene saldo)',
    async () => {
      E.cancelar8 = await intentarCancelar(
        jefe.p,
        E.folio,
        'El cliente desiste del servicio',
        'E143-8-cancelar-422',
      );
      await anotar(8);
    },
  );

  // ---------------------------------------------------------------- 9. La caja devuelve el anticipo en dinero.
  await paso('14.3 · 9. La caja devuelve los 500.00 del anticipo en dinero', async () => {
    const p = cajero.p;
    const folio = E.cancelar8?.folios?.[0] ?? E.pasos.at(-1)?.anticipo?.folios?.[0];
    await turnoAbierto(p);
    await irA(p, 'Ventas', 'Anticipos');
    await p.getByRole('button', { name: `Ver ${folio}` }).click();
    const d = p.locator('app-anticipo-detalle');
    await d.locator('[data-saldo]').waitFor();
    await d.getByText('En dinero', { exact: true }).click();
    await d.getByLabel('Importe a devolver').fill(e3.anticipo);
    await d.locator('ui-selector').locator('button, [role=combobox]').first().click();
    await p.getByRole('option', { name: new RegExp(e3.motivoAnticipo) }).click();
    await foto(p, 'E143-9-devolver');
    const saldoAntes = limpio(await d.locator('[data-saldo]').innerText());
    await d.locator('[data-devolver]').click();
    // Si VEN pide autorización, la da el supervisor en esta terminal.
    const pide = p.getByLabel('Acceso del autorizador');
    await pide.or(d.locator('[data-devuelto]')).first().waitFor();
    E.devolucionAnticipo = { folio, pidio: await pide.isVisible() };
    if (E.devolucionAnticipo.pidio) {
      await autorizarAqui(p, s.supervisor, 'El cliente desiste');
      await p.locator('app-dialogo-autorizacion [data-autorizar]').click();
    }
    await d.locator('[data-devuelto]').waitFor();
    E.devolucionAnticipo.aviso = limpio(await d.locator('[data-devuelto]').innerText());
    // El aviso sale antes de que el panel vuelva a leer el anticipo: se espera (hasta 5 s) a que el saldo cambie.
    let saldo = limpio(await d.locator('[data-saldo]').innerText());
    for (let i = 0; i < 20 && saldo === saldoAntes; i++) {
      await p.waitForTimeout(250);
      saldo = limpio(await d.locator('[data-saldo]').innerText());
    }
    E.devolucionAnticipo.saldo = saldo;
    await foto(p, 'E143-9-devuelto');
    await d.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await anotar(9);
  });

  // ---------------------------------------------------------------- 10. Cancelar: se sueltan las reservas.
  await paso(
    '14.3 · 10. Cancelar la orden: se sueltan las reservas, ningún documento',
    async () => {
      E.cancelar10 = await intentarCancelar(
        jefe.p,
        E.folio,
        'El cliente desiste del servicio',
        'E143-10-cancelada',
      );
      await anotar(10);
    },
  );
}
