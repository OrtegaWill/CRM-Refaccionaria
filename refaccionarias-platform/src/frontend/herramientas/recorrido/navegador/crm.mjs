// Guion de seguimiento (IT-078; SPEC-CRM-001 §6.1, iteración 4). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`.
// El vendedor ve sus pendientes, registra el seguimiento de una cotización por vencer (con la respuesta perdida), deja y cierra
// una tarea; el supervisor reasigna la vencida (con una corrección ajena en medio); dirección solo consulta. Nunca `page.goto`.
import { randomUUID } from 'node:crypto';
import { entrar, foto, limpio, observado, paso, siembra } from './lib.mjs';

const api = siembra.api;
const T = siembra.textos;

const riel = (p) => p.locator('nav.riel a.seccion[aria-label^="Seguimiento"]');
const menu = (p) => riel(p).getAttribute('aria-label');
const esperarMenu = (p, texto) => p.locator(`nav.riel a.seccion[aria-label="${texto}"]`).waitFor();

/**
 * El rótulo del menú cambia con el número: se entra por el riel y no por el nombre exacto. Diseño 2026-12: las subsecciones
 * que no son pestaña están en «Más opciones»; si no está a la vista, se abre ese menú.
 */
async function ir(p, subseccion) {
  await riel(p).click();
  await p.locator('nav.subsecciones').waitFor();
  const pestana = p.locator('nav.subsecciones a:not([data-menu-mas] a)', { hasText: subseccion });
  if (!(await pestana.count())) {
    await abrirMas(p);
    await p.locator('[data-menu-mas] a', { hasText: subseccion }).first().click();
  } else await pestana.first().click();
  await p.getByRole('heading', { name: subseccion, level: 2 }).waitFor();
}
/** Abre «Más opciones» (si la sección lo tiene) y espera a que se vea su lista. */
async function abrirMas(p) {
  const mas = p.locator('[data-mas-opciones]').first();
  if (!(await mas.count())) return false;
  if ((await mas.getAttribute('aria-expanded')) !== 'true') await mas.click();
  await p.locator('[data-menu-mas]').waitFor();
  return true;
}
/** Orden de referencia de las subsecciones de Seguimiento (el del prototipo lo revisa el recorrido del rediseño). */
const ORDEN = [
  'Mis tareas',
  'Por seguir',
  'Prospectos',
  'Oportunidades',
  'Embudo',
  'Segmentos',
  'Equipo',
  'Indicadores',
];
/** Todas las subsecciones ofrecidas: pestañas y «Más opciones», en el orden de referencia. */
async function subsecciones(p) {
  await p.locator('nav.subsecciones').waitFor();
  const conMas = await abrirMas(p);
  const todas = [
    ...(await p.locator('nav.subsecciones a').allInnerTexts()),
    ...(await p.locator('[data-menu-mas] a').allInnerTexts()),
  ].map(limpio);
  if (conMas) {
    await p.locator('[data-mas-opciones]').first().click();
    await p.locator('[data-menu-mas]').waitFor({ state: 'detached' });
  }
  const pos = (t) => (ORDEN.includes(t) ? ORDEN.indexOf(t) : ORDEN.length);
  return [...new Set(todas)].sort((x, y) => pos(x) - pos(y)).join(',');
}
const fila = (p, trozo) => p.locator('[role=row]', { hasText: trozo }).first();
const tabla = async (p) => limpio(await p.locator('ui-tabla').innerText());
const situacion = (p, nombre) => p.getByRole('radio', { name: nombre });

async function elegir(p, ambito, etiqueta, opcion) {
  await ambito.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion }).click();
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {});
  const v = await entrar(navegador, 'vendedor', s.vendedor);
  const p = v.p;

  await paso('A. El vendedor entra y ve sus pendientes', async () => {
    const m = p.locator('app-mis-pendientes');
    await m.locator('[data-numeros]').waitFor();
    await esperarMenu(p, 'Seguimiento, 1 pendiente');
    R.inicio = {
      vencidas: limpio(await m.locator('[data-vencidas]').innerText()),
      hoy: limpio(await m.locator('[data-hoy]').innerText()),
      documento: limpio(await m.locator('[data-documento]').innerText()),
      menu: await menu(p),
    };
    await foto(p, 'S1-inicio-vendedor');
  });

  await paso(
    'B. Registra el seguimiento de la cotización por vencer y se pierde la respuesta',
    async () => {
      await ir(p, 'Por seguir');
      R.subVendedor = await subsecciones(p);
      await situacion(p, 'Por vencer').click();
      await fila(p, s.cotizacion.folio).waitFor();
      R.filaAntes = limpio(await fila(p, s.cotizacion.folio).innerText());
      await foto(p, 'S2-cotizaciones-por-vencer');
      await p
        .getByRole('button', { name: `Registrar seguimiento de ${s.cotizacion.folio}` })
        .click();
      const panel = p.locator('app-panel-registro');
      await panel.waitFor();
      await elegir(p, panel, 'Contacto', s.nombres.contacto);
      await panel.getByLabel('Qué se habló').fill(T.resumen);
      await panel.locator('[data-dejar-tarea]').check();
      await panel.getByLabel('Asunto de la tarea').fill(T.tareaDeHoy);
      await panel.getByLabel(/^Fecha de compromiso/).fill(s.hoy);
      await foto(p, 'S3-registro');
      const corte = (R.corte = { cortado: false, texto: '' });
      await v.ctx.route('**/api/v1/crm/interacciones', async (route) => {
        if (!corte.cortado && route.request().method() === 'POST') {
          corte.cortado = true;
          observado.redCortadaAposta = true;
          await route.fetch(); // el servidor sí lo guarda...
          await route.abort('connectionreset'); // ...pero la respuesta se pierde
        } else await route.continue();
      });
      await panel.getByRole('button', { name: 'Guardar', exact: true }).click();
      await panel.locator('[data-por-confirmar]').waitFor();
      corte.texto = limpio(await panel.locator('[data-por-confirmar]').innerText());
      await foto(p, 'S4-sin-respuesta');
      await panel.locator('[data-reintentar]').click();
      await panel.waitFor({ state: 'detached' });
      await v.ctx.unroute('**/api/v1/crm/interacciones');
      observado.redCortadaAposta = false;
      await fila(p, T.tareaDeHoy).waitFor();
      R.filaDespues = limpio(await fila(p, s.cotizacion.folio).innerText());
      await esperarMenu(p, 'Seguimiento, 2 pendientes');
      R.menuConTarea = await menu(p);
      await foto(p, 'S5-con-seguimiento');
    },
  );

  await paso('C. «Abrir cotización» lleva a su detalle', async () => {
    await p.getByRole('button', { name: `Abrir cotización ${s.cotizacion.folio}` }).click();
    const d = p.locator('app-cotizacion-detalle');
    await d.locator('[data-folio]').waitFor();
    await d.locator('[data-seguimiento]').waitFor();
    R.abierta = {
      folio: limpio(await d.locator('[data-folio]').innerText()),
      seguimiento: true,
    };
    await foto(p, 'S6-cotizacion');
    await p.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
  });

  await paso('D. La ficha del cliente tiene su pestaña de seguimiento', async () => {
    await p.locator('nav.riel a.seccion[aria-label="Clientes"]').click();
    await p.getByRole('button', { name: `Abrir la ficha de ${s.cliente}` }).click();
    await p.getByRole('tab', { name: 'Seguimiento' }).click();
    const sec = p.locator('app-seguimiento-del-tercero');
    await sec.locator('[data-interaccion]').first().waitFor();
    R.ficha = limpio(await sec.innerText());
    await foto(p, 'S7-ficha');
  });

  await paso('E. Cierra la tarea de hoy con su resultado', async () => {
    await ir(p, 'Mis tareas');
    await situacion(p, /^Hoy \(1\)/).click();
    await fila(p, T.tareaDeHoy).waitFor();
    await foto(p, 'S8-tareas-de-hoy');
    await fila(p, T.tareaDeHoy).dblclick();
    const panel = p.locator('app-panel-tarea');
    await panel.locator('[data-cerrar]').click();
    await panel.getByLabel('Resultado').fill(T.resultado);
    await foto(p, 'S9-cerrar');
    await panel.getByRole('button', { name: 'Guardar', exact: true }).click();
    await panel.waitFor({ state: 'detached' });
    await esperarMenu(p, 'Seguimiento, 1 pendiente');
    R.menuTrasCerrar = await menu(p);
    await situacion(p, 'Cerradas').click();
    await fila(p, T.tareaDeHoy).waitFor();
    R.cerradas = await tabla(p);
    await foto(p, 'S10-cerradas');
  });
  await v.ctx.close();

  await paso(
    'F. El supervisor reasigna la vencida del equipo con un cambio ajeno en medio',
    async () => {
      const sup = await entrar(navegador, 'supervisor', s.supervisor);
      const q = sup.p;
      const equipo = q.locator('app-mis-pendientes [data-equipo]');
      await equipo.waitFor();
      R.inicioSupervisor = limpio(await equipo.innerText());
      await foto(q, 'S11-inicio-supervisor');
      await ir(q, 'Por seguir');
      await q.locator('nav.subsecciones').waitFor();
      R.subSupervisor = await subsecciones(q);
      await situacion(q, 'Por vencer').click();
      await fila(q, s.cotizacion.folio).waitFor();
      R.cotizacionSupervisor = limpio(await fila(q, s.cotizacion.folio).innerText());
      await foto(q, 'S12-cotizaciones-supervisor');
      await ir(q, 'Equipo');
      await fila(q, T.vencida).waitFor();
      await foto(q, 'S13-equipo');
      await fila(q, T.vencida).dblclick();
      const panel = q.locator('app-panel-tarea');
      await panel.locator('[data-reasignar]').click();
      await elegir(q, panel, 'Nuevo responsable', s.nombres.supervisor);
      const cab = {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${s.admin.token}`,
        'X-Dispositivo': s.admin.terminal,
      };
      const actual = await (
        await fetch(`${api}/crm/tareas/${s.vencidaId}`, { headers: cab })
      ).json();
      // Otra sesión corrige el asunto sin tocar la fecha (una vencida lo admite): la versión que ve el supervisor queda vieja.
      const r = await fetch(`${api}/crm/tareas/${s.vencidaId}`, {
        method: 'PUT',
        headers: { ...cab, 'Idempotency-Key': randomUUID() },
        body: JSON.stringify({ asunto: T.corregida, version: actual.version }),
      });
      R.cambioAjeno = r.status;
      observado.conflictoAposta = true; // el 409 de versión vieja lo provoca el guion
      await panel.getByRole('button', { name: 'Guardar', exact: true }).click();
      await panel.locator('[data-cambios]').waitFor();
      R.conflicto = {
        aviso: limpio(await panel.locator('[data-cambios]').innerText()),
        elegido: limpio(
          await panel.getByRole('combobox', { name: 'Nuevo responsable', exact: true }).innerText(),
        ),
      };
      await foto(q, 'S14-conflicto');
      // No se reenvía solo: la persona revisa y vuelve a guardar, ya sobre lo vigente.
      await panel.getByRole('button', { name: 'Guardar', exact: true }).click();
      await panel.waitFor({ state: 'detached' });
      observado.conflictoAposta = false;
      await fila(q, s.nombres.supervisor).waitFor();
      R.equipoTrasReasignar = limpio(await fila(q, T.corregida).innerText());
      await foto(q, 'S16-reasignada');
      await ir(q, 'Indicadores');
      await q.locator('app-crm-indicadores [data-tarjeta-conversion]').waitFor();
      R.indicadores = limpio(await q.locator('app-crm-indicadores .tarjetas').innerText());
      await foto(q, 'S17-indicadores');
      const conversion = () =>
        q
          .locator('app-crm-indicadores [data-documento]')
          .evaluateAll((ds) =>
            ds.map((d) => [...d.children].map((e) => e.textContent.replace(/\s+/g, ' ').trim())),
          );
      R.conversion = await conversion();
      // Periodo propio, sin cierres de nadie: no depende de lo que dejaron los recorridos anteriores.
      const pagina = q.locator('app-crm-indicadores');
      await pagina.getByLabel(/^Desde/).fill('2001-01-01');
      await pagina.getByLabel(/^Hasta/).fill('2001-01-31');
      await pagina.getByRole('button', { name: 'Consultar', exact: true }).click();
      await pagina.locator('[data-tarjeta-conversion]', { hasText: '2001' }).waitFor();
      R.conversionSinCierres = await conversion();
      await foto(q, 'S17b-sin-cierres');
      await sup.ctx.close();
    },
  );

  await paso('G. Dirección consulta y no escribe', async () => {
    const dir = await entrar(navegador, 'direccion', s.direccion);
    const q = dir.p;
    await q.locator('app-mis-pendientes [data-numeros]').waitFor();
    await foto(q, 'S18-inicio-direccion');
    await ir(q, 'Equipo');
    await fila(q, T.corregida).waitFor();
    R.subDireccion = await subsecciones(q);
    const equipo = await tabla(q);
    const nuevaTarea = await q.locator('[data-nueva-tarea]').count();
    await fila(q, T.corregida).dblclick();
    const panel = q.locator('app-panel-tarea');
    await panel.locator('[data-asunto]').waitFor();
    const acciones = await panel
      .locator('[data-corregir], [data-reasignar], [data-cerrar]')
      .count();
    R.direccion = { equipo, nuevaTarea, acciones };
    await foto(q, 'S19-direccion-tarea');
    await q.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await panel.waitFor({ state: 'detached' });
    await ir(q, 'Indicadores');
    await q.locator('app-crm-indicadores [data-tarjeta-conversion]').waitFor();
    await foto(q, 'S20-direccion-indicadores');
    await dir.ctx.close();
  });
}
