// Guion «tienda» (IT-062). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Parte de una instalación vacía con solo el primer
// administrador y hace TODO con la pantalla: ninguna llamada directa a la API para configurar. Nunca `page.goto` después de entrar.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import {
  autorizarAqui,
  base,
  deDonde,
  entrar,
  foto,
  irA,
  limpio,
  observado,
  paso,
  registrar,
  texto,
  ver50,
} from './lib.mjs';

const ESPERA = 8000; // ninguna espera pasa de 8 s: si algo no aparece, falla con su captura y su causa

/** Elige una opción de un selector del Design System por el nombre de su etiqueta (nunca por identificador). */
const elegir = async (p, etiqueta, opcion) => {
  await p.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion }).first().click();
};
/** Elige en un `<select>` nativo por el texto visible de la opción. */
const elegirNativo = async (p, selector, opcion) => {
  const loc = typeof selector === 'string' ? p.locator(selector) : selector;
  const valor = await loc.evaluate(
    (s, rx) => [...s.options].find((o) => new RegExp(rx, 'i').test(o.textContent.trim()))?.value,
    opcion.source,
  );
  if (valor === undefined) throw new Error('No hay opción ' + opcion + ' en ' + selector);
  await loc.selectOption(valor);
};
const llenar = (p, etiqueta, valor) => p.getByLabel(etiqueta, { exact: true }).fill(valor);
const boton = (p, nombre) => p.getByRole('button', { name: nombre });
const contrasenaNueva = () => 'Tn' + Math.random().toString(36).slice(2, 8); // 8 caracteres, al azar, nunca se imprime

/** Primer acceso por pantalla: entra con la temporal y la aplicación pide cambiarla. */
async function primerAcceso(navegador, nombre, acceso, temporal) {
  const nueva = contrasenaNueva();
  const ctx = await navegador.newContext({
    viewport: { width: 1280, height: 720 },
    locale: 'es-MX',
  });
  const p = await ctx.newPage();
  p.setDefaultTimeout(ESPERA);
  registrar(nombre, p);
  p.on('console', (m) => {
    if (
      m.type() === 'error' &&
      !/\b404 \(Not Found\)|\b428 \(Precondition Required\)/.test(m.text())
    )
      observado.consola.push({ quien: nombre, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien: nombre, texto: String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r.url().replace(base, '');
    if (r.status() >= 500) observado.http5xx.push({ quien: nombre, estado: r.status(), url: u });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(u))
      observado.respuestas404.push({ quien: nombre, url: u });
  });
  await p.goto(base + '/');
  await p.getByLabel('Usuario').fill(acceso);
  await p.getByLabel('Contraseña').fill(temporal);
  await p.getByRole('button', { name: 'Entrar' }).click();
  await p.getByLabel('Contraseña actual').fill(temporal);
  await p.getByLabel('Contraseña nueva', { exact: true }).fill(nueva);
  await p.getByLabel('Repite la contraseña nueva').fill(nueva);
  await boton(p, 'Cambiar contraseña').click();
  await p.locator('app-tablero-de-inicio h1').waitFor(); // Inicio del diseño 2026-12
  return { p, ctx, acceso, contrasena: nueva };
}

/** Crea una copia del rol de origen y un usuario con esa copia, todo desde Administración. Devuelve la contraseña temporal. */
async function crearPersona(a, { rol, copia, nombre, acceso, alTenerTemporal }) {
  await irA(a, 'Administración', 'Roles');
  await ver50(a);
  await a.getByRole('button', { name: 'Ver el rol ' + rol, exact: true }).click();
  await llenar(a, 'Nombre de la copia', copia);
  await boton(a, 'Crear copia').click();
  // El aviso emergente se junta con el anterior si aún está a la vista («+1»): se comprueba que la copia ya está en la lista.
  await a.getByRole('button', { name: 'Abrir el rol ' + copia, exact: true }).waitFor();
  await a.keyboard.press('Escape');
  await irA(a, 'Administración', 'Usuarios');
  await boton(a, /Nuevo usuario/)
    .first()
    .click();
  await llenar(a, 'Nombre', nombre);
  await llenar(a, 'Nombre de acceso', acceso);
  await boton(a, 'Crear usuario').click();
  await a.locator('[data-temporal]').waitFor();
  const temporal = limpio(await a.locator('[data-temporal]').innerText());
  alTenerTemporal(temporal); // se guarda ya: se muestra una sola vez y un fallo posterior no debe perderla
  await boton(a, 'Listo').click();
  await boton(a, 'Abrir a ' + nombre).click();
  await elegir(a, 'Rol', copia);
  const empresa = a.getByRole('radio', { name: 'Toda la empresa' });
  await empresa.click();
  await a.waitForFunction(() =>
    [...document.querySelectorAll('[role=radio]')].some(
      (e) =>
        e.textContent.trim() === 'Toda la empresa' && e.getAttribute('aria-checked') === 'true',
    ),
  );
  await boton(a, 'Agregar asignación').click();
  await a.waitForTimeout(800);
  await a.keyboard.press('Escape');
  return temporal;
}

/** Los avisos emergentes tapan los botones de abajo a la derecha: la persona los cierra con su «×» antes de seguir. */
async function cerrarAvisos(p) {
  const cerrar = p.locator('ui-notificaciones button');
  for (let i = 0; i < 10 && (await cerrar.count()) > 0; i++)
    await cerrar
      .first()
      .click({ timeout: 2000 })
      .catch(() => {});
}

/** Un elemento de un catálogo de Administración → Catálogos. */
async function elementoDeCatalogo(
  a,
  catalogo,
  { clave, descripcion, tipoMotivo, tipoForma, pideReferencia },
) {
  await irA(a, 'Administración', 'Catálogos');
  await a.getByRole('radio', { name: catalogo, exact: true }).click();
  await boton(a, 'Nuevo elemento').first().click();
  await llenar(a, 'Clave', clave);
  await llenar(a, 'Descripción', descripcion);
  if (tipoMotivo) await elegirNativo(a, '#tipo-motivo', tipoMotivo);
  if (tipoForma) await elegirNativo(a, '#tipo-forma', tipoForma);
  if (pideReferencia) await a.locator('[data-requiere-referencia]').check();
  await boton(a, 'Crear elemento').click();
  await a.getByText(clave, { exact: true }).first().waitFor();
}

async function parametro(a, codigo, nivel, opcion) {
  await irA(a, 'Administración', 'Parámetros');
  // La lista viene paginada y el filtro por módulo solo ofrece los de la página a la vista: se busca por código, que lee todas.
  await a.getByRole('searchbox', { name: 'Buscar por nombre o código' }).fill(codigo);
  await boton(a, 'Editar ' + codigo).click();
  await elegirNativo(a, `#valor-${nivel}`, opcion);
  await boton(a, 'Guardar en ' + nivel).click();
  await a.locator(`[data-valor-nivel="${nivel}"]`, { hasText: 'Excepción' }).waitFor();
  await a.keyboard.press('Escape');
}

export async function recorrer({ navegador, siembra: s }) {
  // El estado de las personas y lo observado se guarda entre corridas: `--fases` repite solo algunas sobre el mismo entorno.
  const ARCHIVO = '/pw/estado-tienda.json';
  const guardado = existsSync(ARCHIVO)
    ? JSON.parse(readFileSync(ARCHIVO, 'utf8'))
    : { personas: {}, datos: {} };
  const R = (observado.datos = { identificadoresVisibles: 0, ...guardado.datos });
  const guardar = () =>
    writeFileSync(ARCHIVO, JSON.stringify({ personas: guardado.personas, datos: R }));
  guardado.personas.admin ??= {
    acceso: s.admin.acceso,
    temporal: s.admin.contrasenaTemporal,
  };
  const abiertas = {};
  /** La sesión de una persona: el primer acceso (cambia la temporal) o, si ya lo hizo, entrar con su contraseña. */
  const sesion = async (nombre) => {
    if (abiertas[nombre]) return abiertas[nombre];
    const g = guardado.personas[nombre];
    let r;
    if (g.contrasena) {
      const x = await entrar(navegador, nombre, g);
      x.p.setDefaultTimeout(ESPERA);
      r = { p: x.p, acceso: g.acceso, contrasena: g.contrasena };
    } else {
      r = await primerAcceso(navegador, nombre, g.acceso, g.temporal);
      guardado.personas[nombre] = { acceso: g.acceso, contrasena: r.contrasena };
      guardar();
    }
    return (abiertas[nombre] = r);
  };
  const fase = async (letra, nombre, f) => {
    if (s.fases && !s.fases.includes(letra)) return;
    await paso(`${letra}. ${nombre}`, f);
    guardar();
  };
  const HEX = /\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b/i;
  const admin = () => sesion('admin').then((x) => x.p);

  await fase('A', 'El administrador ve qué falta para vender', async () => {
    const a = await admin();
    await irA(a, 'Administración');
    await a.locator('[data-falta-para-vender]').waitFor();
    R.avisoInicial = true;
    R.avisoTexto = limpio(await a.locator('[data-falta-para-vender]').innerText());
    await foto(a, 'A1-falta-para-vender');
  });

  await fase('B', 'Cajero y gerente: copia del rol de origen y usuario, por pantalla', async () => {
    const a = await admin();
    await crearPersona(a, {
      rol: 'Cajero',
      copia: 'Cajero de prueba',
      nombre: 'Cajero de Prueba',
      acceso: 'cajero1',
      alTenerTemporal: (x) => {
        guardado.personas.cajero = { acceso: 'cajero1', temporal: x };
        guardar();
      },
    });
    await crearPersona(a, {
      rol: 'Gerente de sucursal',
      copia: 'Gerente de prueba',
      nombre: 'Gerente de Prueba',
      acceso: 'gerente1',
      alTenerTemporal: (x) => {
        guardado.personas.gerente = { acceso: 'gerente1', temporal: x };
        guardar();
      },
    });
    await foto(a, 'B1-usuarios');
  });

  await fase('C1', 'Almacén', async () => {
    const a = await admin();
    await irA(a, 'Existencias', 'Almacenes');
    await boton(a, /Nuevo almacén/)
      .first()
      .click();
    await llenar(a, 'Clave', 'PRINCIPAL');
    await llenar(a, 'Nombre', 'Almacén principal');
    await boton(a, 'Crear almacén').click();
    await a.getByText('Almacén principal').first().waitFor();
  });
  await fase('C2', 'Unidad de medida', async () => {
    const a = await admin();
    await irA(a, 'Catálogo', 'Clasificaciones');
    await a.getByRole('radio', { name: 'Unidades de medida' }).click();
    await boton(a, /Nueva unidad/)
      .first()
      .click();
    await llenar(a, 'Clave', 'PZA');
    await llenar(a, 'Nombre', 'Pieza');
    await boton(a, /^Crear /).click();
    await a.getByText('Pieza', { exact: true }).first().waitFor();
  });
  await fase('C3', 'Impuesto', async () => {
    const a = await admin();
    await irA(a, 'Catálogo', 'Impuestos');
    await boton(a, /Nuevo impuesto/)
      .first()
      .click();
    await llenar(a, 'Clave', 'IVA16');
    await llenar(a, 'Nombre', 'IVA 16 %');
    await llenar(a, 'Tasa (%)', '16');
    await boton(a, 'Crear impuesto').click();
    await a.getByText('IVA 16 %').first().waitFor();
  });
  await fase('C4', 'Lista de precios', async () => {
    const a = await admin();
    await irA(a, 'Catálogo', 'Listas de precios');
    await boton(a, /Nueva lista/)
      .first()
      .click();
    await llenar(a, 'Clave', 'MOSTRADOR');
    await llenar(a, 'Nombre', 'Lista de mostrador');
    await a.getByRole('combobox', { name: 'Moneda', exact: true }).click();
    await a.getByRole('option').first().click();
    await a.getByLabel(/incluye impuesto/i).check();
    await boton(a, 'Crear lista').click();
    await a.getByText('Lista de mostrador').first().waitFor();
    await foto(a, 'C1-lista');
  });

  const productos = [
    ['BAL-001', 'Balata delantera de prueba', '40.00', '116.00'],
    ['BAL-EQ1', 'Balata equivalente de prueba', '30.00', '98.00'],
  ];
  await fase('D1', 'Productos', async () => {
    const a = await admin();
    for (const [codigo, nombre, costo] of productos) {
      await irA(a, 'Catálogo', 'Conceptos');
      await boton(a, /Nuevo concepto/)
        .first()
        .click();
      await llenar(a, 'Código interno', codigo);
      await llenar(a, 'Nombre', nombre);
      await elegir(a, 'Unidad de medida', /Pieza/);
      await llenar(a, 'Costo de referencia', costo);
      await a.getByLabel(/IVA 16 %/).check();
      await boton(a, 'Crear concepto').click();
      await a.getByText(codigo, { exact: true }).first().waitFor();
    }
  });
  await fase('D2', 'Precios', async () => {
    const a = await admin();
    R.precios ??= [];
    for (const [codigo, , , precio] of productos) {
      if (R.precios.includes(codigo)) continue; // ya guardado en una corrida anterior del mismo entorno
      await irA(a, 'Catálogo', 'Precios');
      await boton(a, 'Nuevo precio').first().click();
      const panel = a.getByRole('dialog');
      await panel.getByRole('combobox', { name: 'Lista de precios', exact: true }).click();
      await a
        .getByRole('option', { name: /Lista de mostrador/ })
        .first()
        .click();
      await panel.getByLabel(/^Buscar concepto/i).fill(codigo);
      await panel.getByRole('combobox', { name: 'Concepto', exact: true }).click();
      await a
        .getByRole('option', { name: new RegExp(codigo) })
        .first()
        .click();
      await llenar(a, 'Importe', precio);
      await boton(a, 'Guardar precio').click();
      // Sin advertencias el panel se cierra solo y avisa «Precio guardado» (el aviso emergente se junta con otro a la vista: se espera el cierre).
      await a.getByRole('dialog').waitFor({ state: 'hidden' });
      R.precios.push(codigo);
      guardar();
    }
    await foto(a, 'D1-precios');
  });

  await fase('E1', 'Formas de pago', async () => {
    const a = await admin();
    await elementoDeCatalogo(a, 'Formas de pago', {
      clave: 'contado',
      descripcion: 'Efectivo de mostrador',
      tipoForma: /efectivo/,
    });
    await elementoDeCatalogo(a, 'Formas de pago', {
      clave: 'terminal',
      descripcion: 'Tarjeta de terminal',
      tipoForma: /electr/,
      pideReferencia: true,
    });
  });
  await fase('E2', 'Motivos', async () => {
    const a = await admin();
    await elementoDeCatalogo(a, 'Motivos', {
      clave: 'CAN',
      descripcion: 'Error de captura',
      tipoMotivo: /^Cancelación de venta/,
    });
    await elementoDeCatalogo(a, 'Motivos', {
      clave: 'DEV',
      descripcion: 'Pieza no necesaria',
      tipoMotivo: /^Devolución de venta/,
    });
    await foto(a, 'E1-motivos');
  });
  await fase('E3', 'Caja', async () => {
    const a = await admin();
    await irA(a, 'Caja', 'Cajas');
    await boton(a, /Nueva caja/)
      .first()
      .click();
    await llenar(a, 'Clave', 'C1');
    await llenar(a, 'Nombre', 'Caja uno');
    await boton(a, 'Guardar').last().click();
    await a.getByText('Caja uno').first().waitFor();
  });

  await fase('F', 'Parámetros por nombre: almacén y lista de venta', async () => {
    const a = await admin();
    await parametro(a, 'ven.almacen_venta', 'sucursal', /Almacén principal/);
    await parametro(a, 'ven.lista_precio_por_omision', 'empresa', /Lista de mostrador/);
    const cuerpo = await texto(a, 6000);
    if (HEX.test(cuerpo)) R.identificadoresVisibles += 1;
    await foto(a, 'F1-parametros');
    await irA(a, 'Administración');
    await a.waitForTimeout(1500);
    R.avisoFinal = (await a.locator('[data-falta-para-vender]').count()) > 0;
    await foto(a, 'F2-nada-falta');
  });

  await fase('G', 'Existencias por archivo', async () => {
    const a = await admin();
    await irA(a, 'Existencias', 'Existencia inicial');
    await elegir(a, 'Almacén de la existencia inicial', /Almacén principal/);
    await a.locator('[data-archivo]').setInputFiles({
      name: 'apertura.csv',
      mimeType: 'text/csv',
      buffer: Buffer.from('codigo,cantidad,costo_unitario\nBAL-001,50,40.00\nBAL-EQ1,20,30.00\n'),
    });
    await cerrarAvisos(a);
    await a.locator('[data-simular]').click();
    await a.locator('[data-resumen]').waitFor();
    R.simulacion = limpio(await a.locator('[data-resumen]').innerText());
    await foto(a, 'G1-simulado');
    await a.locator('[data-aplicar]').click();
    await a
      .getByText(/Existencia inicial aplicada/)
      .first()
      .waitFor();
  });

  await fase('H', 'El cajero abre su turno', async () => {
    const p = (await sesion('cajero')).p;
    await irA(p, 'Caja', 'Mi turno');
    await p.getByText('Abrir turno').first().waitFor();
    await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
    await p.getByRole('option', { name: /C1/ }).click();
    await p.getByLabel('Fondo inicial').fill('500');
    await p.getByRole('button', { name: 'Abrir turno' }).click();
    await p.locator('[data-turno-abierto]').waitFor();
  });

  const vender = async (p, piezas) => {
    await irA(p, 'Venta');
    await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
    await p.keyboard.press('F2');
    await p.getByLabel('Buscar producto').fill('BAL-001');
    await p.waitForTimeout(700);
    await p.getByLabel('Buscar producto').press('Enter');
    await p.locator('[data-total-venta]').waitFor();
    if (piezas !== 1) {
      await p.getByLabel('Cantidad de BAL-001').fill(String(piezas));
      await p.getByLabel('Cantidad de BAL-001').press('Tab');
    }
    await p.waitForFunction(
      (t) => document.querySelector('[data-total-venta]')?.textContent.includes(t),
      '$' + (116 * piezas).toFixed(2),
    );
    await p.keyboard.press('F9');
    await p.locator('.cobro').waitFor();
  };

  await fase('I', 'Venta en efectivo: 2 piezas, paga 300.00', async () => {
    const p = (await sesion('cajero')).p;
    await vender(p, 2);
    await p.locator('[data-forma="contado"] input').fill('300');
    await p.locator('[data-cambio]').waitFor();
    R.cambio = limpio(await p.locator('[data-cambio]').innerText());
    await foto(p, 'I1-cobro-efectivo');
    await p.locator('[data-forma="contado"] input').press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    await p.locator('.cobro [data-nueva-venta]').click();
  });

  await fase('J', 'Venta con tarjeta: el efectivo ya capturado no se borra', async () => {
    const p = (await sesion('cajero')).p;
    await vender(p, 1);
    await p.locator('[data-forma="contado"] input').fill('16');
    await p.locator('[data-forma="terminal"] input').first().fill('100');
    await p.getByLabel('Folio de aprobación (Tarjeta de terminal)').fill('AUT-TIENDA-1');
    R.efectivoTexto = await p.locator('[data-forma="contado"] input').inputValue();
    R.efectivoConservado = R.efectivoTexto === '16';
    await foto(p, 'J1-efectivo-y-tarjeta');
    await p.locator('[data-forma="terminal"] input').first().press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    await p.locator('.cobro [data-nueva-venta]').click();
  });

  await fase('K', 'Devolución de una pieza, con el motivo creado en pantalla', async () => {
    const p = (await sesion('cajero')).p;
    const supervisor = await sesion('gerente'); // su primer acceso, por pantalla, antes de autorizar
    await irA(p, 'Ventas', 'Documentos');
    const ver = p.getByRole('button', { name: /^Ver documento/ });
    await ver.last().waitFor();
    await ver.last().click();
    await p.locator('[data-total-documento]').waitFor();
    await p.locator('[data-devolver]').first().click();
    await p.locator('[data-lineas]').waitFor();
    await p.locator('input[data-devolver]').first().fill('1');
    await elegir(p, /Destino de/, 'Regresa a la venta');
    await p.locator('[data-importe-devolucion]').waitFor();
    await elegir(p, 'Motivo de la devolución', 'Pieza no necesaria');
    for (const campo of await p.getByLabel(/Referencia del reembolso con/).all())
      await campo.fill('REF-DEV-T');
    await foto(p, 'K1-devolucion');
    // El aviso del plazo sin configurar se lee en palabras: ningún nombre interno en el panel.
    R.avisoPlazo = limpio(await p.locator('[data-advertencia]').first().innerText());
    R.nombresInternos = /\bven\.|devolucion_dias/.test(limpio(await texto(p, 20000)));
    await p.locator('[data-registrar]').click();
    await autorizarAqui(p, supervisor, 'Devolución de prueba autorizada');
    await p.locator('[data-autorizar]').click();
    await p.locator('[data-devuelta]').waitFor();
    await foto(p, 'K2-devuelta');
    await p.locator('[data-listo]').click();
    await p.keyboard.press('Escape'); // la ficha del documento sigue abierta debajo
    await p.getByRole('dialog').waitFor({ state: 'hidden' });
  });

  await fase('K2', 'Cancelar una venta, con el motivo creado en pantalla', async () => {
    const p = (await sesion('cajero')).p;
    const supervisor = await sesion('gerente');
    await vender(p, 3); // 348.00 en efectivo exacto: al cancelar, la caja y la existencia quedan como estaban
    await p.locator('[data-forma="contado"] input').fill('348');
    await p.locator('[data-forma="contado"] input').press('Enter');
    await p.locator('.cobro [data-registrado] code').waitFor();
    const folio = limpio(await p.locator('.cobro [data-registrado] code').innerText());
    await p.locator('.cobro [data-nueva-venta]').click();
    await irA(p, 'Ventas', 'Documentos');
    await p.getByRole('button', { name: `Ver documento ${folio}` }).click();
    await p.locator('[data-total-documento]').waitFor();
    await p.locator('[data-cancelar]').click();
    await p.locator('[data-reembolso]').waitFor();
    await elegir(p, 'Motivo de la cancelación', 'Error de captura');
    await foto(p, 'K3-cancelar');
    await p.locator('[data-cancelar-venta]').click();
    await autorizarAqui(p, supervisor, 'Cancelación de prueba autorizada');
    await p.locator('[data-autorizar]').click();
    await p.locator('[data-cancelada]').waitFor();
    R.reembolsado = limpio(await p.locator('[data-reembolsado]').innerText());
    await foto(p, 'K4-cancelada');
    await p.locator('[data-listo]').click();
    await p.keyboard.press('Escape');
    await p.getByRole('dialog').waitFor({ state: 'hidden' });
  });

  await fase('L', 'Corte del turno', async () => {
    const p = (await sesion('cajero')).p;
    await irA(p, 'Caja', 'Mi turno');
    await p.locator('[data-turno-abierto]').waitFor();
    await p.locator('[data-corte]').click();
    await p.locator('app-corte-dialogo').waitFor();
    // 500.00 de fondo + 232.00 (300.00 menos 68.00 de cambio) + 16.00 de la venta mixta - 116.00 devueltos en efectivo
    // (la venta cancelada suma 348.00 y se reembolsan 348.00: no cambia nada)
    await p.getByLabel('Contado en Efectivo de mostrador').fill('632');
    await p.getByLabel('Contado en Tarjeta de terminal').fill('100');
    // Las formas sin importe se declaran en cero: vacías, el cierre pide confirmación (IT-348).
    for (const c of await p.getByLabel(/^Contado en/).all())
      if (!(await c.inputValue())) await c.fill('0');
    await foto(p, 'L1-corte');
    await p.locator('[data-cerrar-turno]').click();
    await p.locator('[data-corte-cerrado]').waitFor();
    R.corte = limpio(await p.locator('[data-corte-cerrado]').innerText());
    await foto(p, 'L2-turno-cerrado');
    await p.locator('[data-cerrar-corte]').click();
  });

  await fase('M', 'Existencia final en pantalla', async () => {
    const a = await admin();
    await irA(a, 'Existencias'); // la primera pestaña es la lista de existencias
    await a.waitForTimeout(1500);
    const t = limpio(await texto(a, 4000));
    R.existenciaFinal = /BAL-001[^]*?\b48\b/.test(t);
    R.existenciaEsperada = true;
    await foto(a, 'M1-existencias');
  });
}
