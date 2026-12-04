// Guion de facturación contra el simulador (IT-098; SPEC-FIS-001 §6.1). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`.
// El supervisor configura (lugar de expedición y certificado) y el cajero factura, consulta y descarga. Nunca `page.goto`.
import { mkdirSync } from 'node:fs';
import { entrar, foto, irA, limpio, observado, paso as pasoBase, texto } from './lib.mjs';

// Lo aún no capturado responde 404 (lugar de expedición y receptor sin datos fiscales) y la pantalla lo muestra vacío.
// Solo se descuenta en las fases que lo esperan; un 404 en cualquier otra fase sigue siendo falla (IT-099).
// A y E: lugar de expedición y receptor. B: solo el receptor que el cajero llena (el lugar ya está capturado en A).
const SIN_CAPTURAR_POR_FASE = [
  [/^(A|E)\./, /\/fis\/(sucursal|receptores\/[0-9a-f-]{36})$/],
  [/^B\./, /\/fis\/receptores\/[0-9a-f-]{36}$/],
];

async function paso(nombre, f) {
  const desde = observado.respuestas404.length;
  try {
    await pasoBase(nombre, f);
  } finally {
    const esperado = SIN_CAPTURAR_POR_FASE.find(([fase]) => fase.test(nombre))?.[1];
    if (esperado) {
      observado.esperados404 ??= [];
      for (const r of observado.respuestas404.splice(desde)) {
        (esperado.test(r.url) ? observado.esperados404 : observado.respuestas404).push(r);
      }
    }
  }
}

async function abrirDocumento(p, folio) {
  await p.keyboard.press('Escape');
  await p.waitForTimeout(500);
  await irA(p, 'Ventas', 'Documentos');
  await p.getByLabel('Folio', { exact: true }).fill(folio);
  const ver = p.getByRole('button', { name: `Ver documento ${folio}` });
  await ver.waitFor();
  await ver.click();
  await p.locator('[data-total-documento]').waitFor();
}

async function descargarXml(p, nombre) {
  mkdirSync('/pw/descargas', { recursive: true });
  const [d] = await Promise.all([
    p.waitForEvent('download'),
    p.locator('[data-xml]').last().click(),
  ]);
  const ruta = `descargas/${nombre}.xml`;
  await d.saveAs(`/pw/${ruta}`);
  observado.datos[`nombre_${nombre}`] = d.suggestedFilename();
  return ruta;
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {});
  const sup = await entrar(navegador, 'supervisor', s.supervisor);
  const a = sup.p;

  // El ambiente del emisor (Simulado) no lo cubre este recorrido: la pantalla ya no lo ofrece (IT-099).
  await paso('A. Configurar: faltantes, lugar de expedición y certificado inventado', async () => {
    await irA(a, 'Administración', 'Configuración fiscal');
    await a.locator('[data-faltantes]').waitFor();
    R.faltantesAntes = limpio(await a.locator('[data-faltantes]').innerText());
    await foto(a, 'A1-faltantes');
    await a.getByLabel('Código postal', { exact: true }).fill(s.receptor.cp);
    await a.getByLabel('Zona horaria').fill('America/Mexico_City');
    await a.getByRole('button', { name: 'Guardar lugar de expedición' }).click();
    await a.waitForTimeout(1500);
    await foto(a, 'A2-emisor-y-sucursal');
    await a.getByRole('tab', { name: 'Certificados' }).click();
    await a
      .getByRole('button', { name: /Cargar (certificado|el primero)/ })
      .first()
      .click();
    await a.locator('input[data-cer]').setInputFiles('/pw/fis/inventado.cer');
    await a.locator('input[data-key]').setInputFiles('/pw/fis/inventado.key');
    await a.getByLabel('Contraseña de la llave').fill(s.contrasenaLlave);
    await a.getByLabel(/certificado de sello digital/).check();
    await foto(a, 'A3-cargar-certificado');
    await a.getByRole('button', { name: 'Cargar certificado' }).last().click();
    await a.locator('[data-lista]').waitFor();
    R.preparacionLista = true;
    await foto(a, 'A4-configuracion-completa');
    for (const [i, nombre] of ['Claves', 'Unidades', 'Impuestos', 'Formas de pago'].entries()) {
      await a.getByRole('tab', { name: nombre, exact: true }).click();
      await a.waitForTimeout(1200);
      await foto(a, `A5-${i + 1}-correspondencias`);
    }
  });

  const caj = await entrar(navegador, 'cajero', s.cajero);
  const p = caj.p;

  await paso(
    'B. Facturar una venta: capturar datos fiscales, solicitar y esperar el timbre',
    async () => {
      await abrirDocumento(p, s.venta.folio);
      await p.locator('[data-facturar-venta]').click();
      await p.locator('[data-sin-datos]').waitFor();
      await foto(p, 'B1-sin-datos-fiscales');
      await p.locator('[data-capturar]').click();
      await p.getByLabel('RFC', { exact: true }).fill(s.receptor.rfc);
      await p.getByLabel('Nombre o razón social').fill(s.receptor.nombre);
      await p.getByLabel('Régimen fiscal', { exact: true }).fill(s.receptor.regimen);
      await p.getByLabel('Código postal fiscal', { exact: true }).fill(s.receptor.cp);
      await foto(p, 'B2-receptor');
      await p.getByRole('button', { name: 'Guardar datos fiscales' }).click();
      await p.locator('[data-receptor]').waitFor();
      await p.getByLabel('Uso del CFDI', { exact: true }).fill(s.receptor.uso);
      await foto(p, 'B3-por-facturar');
      await p.locator('button[data-facturar]').click();
      await p.locator('[data-estado-comprobante]').waitFor();
      await foto(p, 'B4-registrada');
      // La cola timbra cada 5 s; el diálogo relee solo.
      await p.waitForFunction(
        () =>
          /[0-9a-f]{8}-[0-9a-f]{4}-/i.test(
            document.querySelector('[data-uuid]')?.textContent ?? '',
          ),
        null,
        { timeout: 60000 },
      );
      R.uuidPantalla = limpio(await p.locator('[data-uuid]').innerText());
      R.totalPantalla = limpio(await p.locator('[data-total-comprobante]').innerText());
      await foto(p, 'B5-timbrada');
      R.xmlDeVenta = await descargarXml(p, 'venta');
      await p.locator('[data-cerrar]').click();
      await p.waitForTimeout(800);
    },
  );

  await paso('C. La venta facturada muestra su estado y ya no se vuelve a facturar', async () => {
    await abrirDocumento(p, s.venta.folio);
    await p.locator('[data-ver-factura]').waitFor();
    R.estadoEnVenta = limpio(await p.locator('[data-estado-fiscal]').innerText());
    R.botonesTrasFacturar = await p.locator('[data-facturar-venta]').count();
    await foto(p, 'C1-venta-facturada');
  });

  await paso(
    'D. Consultar en la lista de facturas, ver el detalle y descargar el XML',
    async () => {
      await p.keyboard.press('Escape');
      await p.waitForTimeout(500);
      await irA(p, 'Ventas', 'Facturas');
      await p.getByLabel('Folio, venta, RFC, nombre o folio fiscal').fill(s.venta.folio);
      const ver = p.getByRole('button', { name: /^Ver comprobante / });
      await ver.first().waitFor();
      await p.waitForTimeout(800);
      R.filasEnLista = await ver.count();
      await foto(p, 'D1-lista');
      await ver.first().click();
      await p.locator('[data-uuid]').waitFor();
      // El botón «Descargar PDF» (data-pdf) se pinta con los datos del comprobante: se espera un poco antes de contarlo.
      await p
        .locator('[data-pdf]')
        .waitFor({ timeout: 5000 })
        .catch(() => {});
      R.hayBotonPdf = (await p.getByRole('button', { name: /PDF/i }).count()) > 0;
      R.detalle = limpio(await texto(p, 4000)).slice(-700);
      await foto(p, 'D2-detalle');
      R.xmlDeLista = await descargarXml(p, 'lista');
    },
  );

  await paso('E. Cliente sin datos fiscales: se avisa y se deja para la global', async () => {
    await abrirDocumento(p, s.ventaSinDatos.folio);
    await p.locator('[data-facturar-venta]').click();
    await p.locator('[data-sin-datos]').waitFor();
    R.sinDatos = limpio(await p.getByRole('dialog').last().innerText());
    await foto(p, 'E1-sin-datos');
    await p.locator('[data-a-la-global]').click();
  });
  console.log('Datos vistos:', JSON.stringify(R));
}
