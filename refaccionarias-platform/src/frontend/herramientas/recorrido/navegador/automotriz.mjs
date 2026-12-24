// Guion del catálogo automotriz (IT-054). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Un catalogador (copia del rol
// de administrador), un cajero y una persona de consulta sin permiso de precio. Todo con datos inventados (Marca Ficticia…).
// Nunca `page.goto`. Lo observado va a `observado.datos`; el orquestador (`../automotriz.mjs`) lo comprueba contra la API y la base.
import { entrar, foto, irA, limpio, observado, paso, texto, ver50 } from './lib.mjs';

const MARCA = 'Marca Ficticia';

/** Elige una opción de un selector por su etiqueta (con o sin búsqueda). */
async function elegirEn(zona, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await (typeof zona.page === 'function' ? zona.page() : zona)
    .getByRole('option', { name: opcion })
    .first()
    .click();
}

/** Los cuatro pasos del vehículo (marca, modelo, año y motor) dentro de `zona`. `motor` es el texto de la opción. */
async function elegirVehiculo(zona, motor) {
  await elegirEn(zona, 'Marca', MARCA);
  await elegirEn(zona, 'Modelo', 'Modelo Uno');
  await elegirEn(zona, 'Año', '2020');
  await elegirEn(zona, 'Motor', motor);
}

/** Escribe en la búsqueda y espera a que la tabla muestre lo esperado; devuelve milisegundos y el texto de los renglones. */
async function buscar(p, campo, q, esperado) {
  await p.getByLabel(campo, { exact: true }).fill('');
  const t0 = Date.now();
  await p.getByLabel(campo, { exact: true }).fill(q);
  await p.waitForFunction((e) => document.querySelector('main')?.innerText.includes(e), esperado, {
    timeout: 15000,
  });
  return Date.now() - t0;
}
const renglones = async (p, selector) =>
  (await p.locator(`${selector} [role=row]:not(.encabezado)`).allInnerTexts()).map(limpio);

/** Cierra el panel o el diálogo de arriba con Escape. */
const cerrar = async (p) => {
  await p.keyboard.press('Escape');
  await p.waitForTimeout(300);
};

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { busquedas: {}, latencias: {} });
  const cat = await entrar(navegador, 'catalogador', s.catalogador);
  const caj = await entrar(navegador, 'cajero', s.cajeroAut);
  const con = await entrar(navegador, 'consulta', s.consulta);
  const c = cat.p;
  const k = caj.p;
  const q = con.p;

  // ---------------------------------------------------------------- A. Versiones del catálogo
  await paso('A. Cargar un paquete con errores, corregirlo, cargarlo y activarlo', async () => {
    R.cargas = [];
    R.solicitudes = [];
    c.on('request', (q) => {
      if (q.method() === 'POST' && /\/aut\/versiones$/.test(q.url()))
        R.solicitudes.push(`pide ${q.headers()['idempotency-key']?.slice(0, 4)}`);
    });
    c.on('requestfailed', (q) => {
      if (q.method() === 'POST' && /\/aut\/versiones$/.test(q.url()))
        R.solicitudes.push(`falla ${q.headers()['idempotency-key']?.slice(0, 4)}`);
    });
    c.on('response', (r) => {
      if (r.request().method() === 'POST' && /\/aut\/versiones$/.test(r.url())) {
        R.solicitudes.push(
          `resp ${r.status()} ${r.request().headers()['idempotency-key']?.slice(0, 4)}`,
        );
        R.cargas.push(r.status());
        const q = r.request();
        r.text()
          .then((t) => {
            (R.cargasDetalle ??= []).push({
              estado: r.status(),
              clave: q.headers()['idempotency-key'],
              tipo: q.headers()['content-type'],
              bytes: (q.postDataBuffer() ?? Buffer.alloc(0)).length,
              cuerpo: t.slice(0, 600),
            });
          })
          .catch(() => {});
      }
    });
    await irA(c, 'Catálogo', 'Versiones del catálogo');
    await c.locator('[data-abrir-carga]').click();
    await c.locator('[data-archivo]').waitFor();
    await c.locator('[data-archivo]').setInputFiles('/pw/paquete-con-errores.zip');
    await c.getByLabel('Número de versión').fill('1');
    await c.locator('[data-cargar]').click();
    await c.locator('[data-resultado]').waitFor();
    R.conErrores = {
      aviso: limpio(await c.locator('[data-resultado]').innerText()),
      filas: (await c.locator('[data-fila-error]').allInnerTexts()).map(limpio),
    };
    await foto(c, 'A1-paquete-con-errores');
    await c.locator('[data-archivo]').setInputFiles('/pw/paquete-sano.zip');
    await c.getByLabel('Número de versión').fill('2');
    // IT-054: el servidor registra la carga pero la respuesta se pierde; el reintento lleva la misma clave y no crea otra versión.
    // El corte se hace en la respuesta, con el protocolo del navegador: el servidor recibe la petición completa (con su archivo) y la
    // respuesta se pierde. (`route.fetch` de Playwright no reenvía el contenido de los archivos de un formulario.)
    let cortada = false;
    const cdp = await c.context().newCDPSession(c);
    await cdp.send('Fetch.enable', {
      patterns: [{ urlPattern: '*/api/v1/aut/versiones', requestStage: 'Response' }],
    });
    cdp.on('Fetch.requestPaused', async (e) => {
      const clave = e.request.headers['Idempotency-Key'] ?? e.request.headers['idempotency-key'];
      if (e.request.method === 'POST' && !cortada) {
        cortada = true;
        R.claveDelCorte = clave;
        observado.redCortadaAposta = true;
        await cdp.send('Fetch.failRequest', {
          requestId: e.requestId,
          errorReason: 'ConnectionReset',
        });
        return;
      }
      if (e.request.method === 'POST' && cortada) R.claveDelReintento ??= clave;
      await cdp.send('Fetch.continueResponse', { requestId: e.requestId });
    });
    await c.locator('[data-cargar]').click();
    await c.locator('[data-error], ui-aviso[tono=peligro]').first().waitFor();
    R.cargaCortada = cortada;
    await foto(c, 'A2a-carga-sin-respuesta');
    await c.locator('[data-cargar]').click();
    await c.locator('[data-resultado]', { hasText: 'Versión 2' }).waitFor();
    await cdp.send('Fetch.disable');
    R.sana = limpio(await c.locator('[data-resultado]').innerText());
    await foto(c, 'A2-paquete-validado');
    await c.getByRole('button', { name: 'Activar la versión 2' }).click();
    await c.getByRole('button', { name: 'Activar', exact: true }).click();
    await c.getByText('Versión 2 activada').first().waitFor();
    R.activada = limpio(await texto(c, 3000));
    await foto(c, 'A3-version-activada');
  });

  // La pieza anterior queda «sustituida» por CAT (por la API, como lo haría quien administra CAT): un producto sustituido ya no admite vínculos nuevos.
  await paso('A4. CAT marca BAL-OLD como sustituida por BAL-001', async () => {
    const sesion = await fetch(`${s.api}/core/sesiones`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Dispositivo': s.tokenTerminal },
      body: JSON.stringify({
        nombreAcceso: s.catalogador.acceso,
        contrasena: s.catalogador.contrasena,
      }),
    }).then((r) => r.json());
    const h = {
      'Content-Type': 'application/json',
      'X-Dispositivo': s.tokenTerminal,
      Authorization: `Bearer ${sesion.tokens.tokenAcceso}`,
    };
    const buscarConcepto = async (cod) =>
      (
        await fetch(`${s.api}/cat/conceptos?pagina=1&tamano=5&q=${cod}`, { headers: h }).then((r) =>
          r.json(),
        )
      ).datos.find((x) => x.codigo === cod);
    const viejo = await buscarConcepto('BAL-OLD');
    const nuevo = await buscarConcepto('BAL-001');
    const r = await fetch(`${s.api}/cat/conceptos/${viejo.id}`, {
      method: 'PUT',
      headers: { ...h, 'Idempotency-Key': crypto.randomUUID() },
      body: JSON.stringify({ estado: 'sustituido', sustitutoId: nuevo.id, version: viejo.version }),
    });
    R.sustitucionPorApi = r.status;
  });

  // La carga grande arranca ahora y sigue en segundo plano mientras se busca y se vende.
  await paso('B. Un paquete grande (202) se carga en segundo plano', async () => {
    await c.locator('[data-archivo]').setInputFiles('/pw/paquete-grande.zip');
    await c.getByLabel('Número de versión').fill('3');
    await c.locator('[data-cargar]').click();
    await c.locator('[data-procesando], [data-resultado]').first().waitFor();
    R.grandeInicio = limpio(
      await c.locator('[data-procesando], [data-resultado]').first().innerText(),
    );
    await foto(c, 'B1-carga-grande');
  });

  // ---------------------------------------------------------------- C. Búsqueda por número, texto y vehículo
  await paso(
    'C. Buscar partes: alterno, equivalente, sin separadores, sustituida y texto',
    async () => {
      await irA(c, 'Catálogo', 'Buscar partes');
      await c.getByLabel('Buscar parte', { exact: true }).waitFor();
      await elegirEn(c, 'Lista de precios', 'Lista de mostrador');
      const B = R.busquedas;
      const hacer = async (clave, q, esperado, foto_) => {
        const ms = await buscar(c, 'Buscar parte', q, esperado);
        await c.waitForTimeout(400);
        R.latencias[clave] = ms;
        B[clave] = {
          q,
          ms,
          filas: await renglones(c, 'app-resultados-de-partes'),
          texto: limpio(await texto(c, 4000)),
        };
        if (foto_) await foto(c, foto_);
      };
      // El interruptor aparece con los primeros resultados.
      await buscar(c, 'Buscar parte', 'ALT 9981x', 'BAL-001');
      await ver50(c);
      await hacer('alterno', 'ALT 9981x', 'BAL-001', 'C1-por-alterno');
      await hacer('equivalente', 'BAL200B', 'BAL-EQ1', 'C2-por-equivalente');
      await hacer('sinSeparadores', 'bal100a', 'BAL-001');
      await hacer('conSeparadores', 'BAL-100-A', 'BAL-001');
      await hacer('sustituida', 'BAL-050', 'BAL-OLD', 'C3-pieza-sustituida');
      await hacer('texto', 'balata', 'BAL-GEN');
      await hacer('sinExistencia', 'FIL-300', 'FIL-001', 'C4-sin-existencia');
      await hacer('sinResultado', 'ZZZ-NO-EXISTE-9', 'Sin resultados');
    },
  );

  await paso('C2. Con vehículo y motor: lo que aplica y lo que hay que verificar', async () => {
    await c.getByLabel('Buscar parte', { exact: true }).fill('');
    await c.keyboard.press('Alt+v');
    const dlg = c.getByRole('dialog');
    await dlg.waitFor();
    await elegirVehiculo(dlg, 'Motor 2.0 ficticio');
    await c.locator('[data-contexto] ui-insignia').first().waitFor();
    const ms = await buscar(c, 'Buscar parte', 'balata', 'BAL-001');
    await c.waitForTimeout(400);
    R.latencias.conVehiculo = ms;
    R.conVehiculo = {
      ms,
      filas: await renglones(c, 'app-resultados-de-partes'),
      contexto: limpio(await c.locator('[data-contexto]').innerText()),
    };
    await foto(c, 'C5-con-vehiculo');
  });

  await paso('C3. Ficha con alternativas, alternos y aplicaciones', async () => {
    await c.getByRole('button', { name: 'Ver la ficha de Balata delantera de prueba' }).click();
    await c.locator('[data-ficha]').waitFor();
    await c.waitForTimeout(600);
    R.ficha = limpio(await c.locator('[data-ficha]').innerText());
    await foto(c, 'C6-ficha');
    await cerrar(c);
  });

  await paso('C4. Vehículo sin motor registrado: nada se presenta como compatible', async () => {
    await c.locator('[data-cambiar-vehiculo]').click();
    const dlg = c.getByRole('dialog');
    await dlg.waitFor();
    await elegirVehiculo(dlg, 'Sin motor registrado');
    await c.waitForTimeout(500);
    await buscar(c, 'Buscar parte', 'balata', 'BAL-EQ1').catch(() => {});
    await c.waitForTimeout(600);
    R.sinMotor = {
      filas: await renglones(c, 'app-resultados-de-partes'),
      texto: limpio(await texto(c, 4000)),
    };
    await foto(c, 'C7-sin-motor');
    await c.getByLabel('Buscar parte', { exact: true }).fill('FIL-300');
    await c.waitForTimeout(1200);
    R.sinMotorFiltro = { filas: await renglones(c, 'app-resultados-de-partes') };
    await foto(c, 'C8-sin-motor-filtro');
    await c.locator('[data-quitar-vehiculo]').click();
  });

  await paso(
    'C5. Partes por vehículo sin motor: no hay tipos con aplicación y no se rellena otro motor',
    async () => {
      await irA(c, 'Catálogo', 'Partes por vehículo');
      await elegirVehiculo(c, 'Sin motor registrado');
      await c.locator('[data-todas]').waitFor();
      await c.waitForTimeout(600);
      R.tiposSinMotor = limpio(await texto(c, 2500));
      await foto(c, 'C9-tipos-sin-motor');
      await c.locator('[data-todas]').click();
      // Si el aviso no sale, se cuenta 0 y la comprobación falla.
      await c
        .locator('[data-aviso-motor]')
        .waitFor({ timeout: 8000 })
        .catch(() => {});
      await c.waitForTimeout(1000);
      R.sinMotorTodas = {
        filas: await renglones(c, 'app-resultados-de-partes'),
        avisoDeMotor: await c.locator('[data-aviso-motor]').count(),
      };
      await foto(c, 'C11-partes-sin-motor');
    },
  );

  // ---------------------------------------------------------------- D. Revisar una aplicación
  await paso('D. Revisar una aplicación: de «verificar» a «aplica»', async () => {
    await irA(c, 'Catálogo', 'Aplicaciones');
    await c.locator('[data-elegir-vehiculo]').click();
    const dlg = c.getByRole('dialog');
    await dlg.waitFor();
    await elegirVehiculo(dlg, 'Motor 2.0 ficticio');
    await c.getByRole('button', { name: 'Revisar la aplicación de BAL-100-A' }).waitFor();
    R.antesDeRevisar = limpio(await texto(c, 3000));
    await foto(c, 'D1-aplicaciones');
    await c.getByRole('button', { name: 'Revisar la aplicación de BAL-100-A' }).click();
    await c.getByLabel('Nota (opcional)').fill('Revisada contra el catálogo ficticio');
    await foto(c, 'D2-revisar');
    await c.getByRole('button', { name: 'Marcar como revisada' }).click();
    await c
      .getByRole('button', { name: 'Revisar la aplicación de BAL-100-A' })
      .waitFor({ state: 'detached' });
    R.despuesDeRevisar = limpio(await texto(c, 3000));
    await foto(c, 'D3-revisada');
  });

  await paso('D2. La búsqueda con ese vehículo ya dice «Aplica» para lo revisado', async () => {
    await irA(c, 'Catálogo', 'Buscar partes');
    await c.keyboard.press('Alt+v');
    const dlg = c.getByRole('dialog');
    await dlg.waitFor();
    await elegirVehiculo(dlg, 'Motor 2.0 ficticio');
    await buscar(c, 'Buscar parte', 'balata', 'BAL-001');
    await c.waitForTimeout(600);
    R.revisadaEnBusqueda = await renglones(c, 'app-resultados-de-partes');
    await foto(c, 'D4-aplica');
    await c.locator('[data-quitar-vehiculo]').click();
  });

  // ---------------------------------------------------------------- E. Vehículo de la unidad de un cliente
  await paso('E. Asignar el vehículo a la unidad de un cliente', async () => {
    await irA(c, 'Clientes', 'Unidades');
    // Diseño 2026-12: las acciones de la unidad, salvo Propietarios, van en «Más acciones».
    const mas = c.getByRole('button', { name: 'Más acciones de la unidad UNIDAD-FIC-01' });
    await mas.waitFor();
    await mas.click();
    const abrir = c
      .locator('.ui-dialogo')
      .getByRole('button', { name: 'Vehículo de la unidad UNIDAD-FIC-01' });
    await abrir.waitFor();
    await abrir.click();
    await c.locator('[data-actual]').waitFor();
    R.unidadAntes = limpio(await c.locator('[data-actual]').innerText());
    await c.locator('[data-cambiar-vehiculo]').click();
    const panel = c.locator('app-vehiculo-de-unidad');
    await elegirVehiculo(panel, 'Motor 2.0 ficticio');
    await c.getByLabel('Placa (opcional)').fill('PLA-001');
    await c.getByLabel('Número de serie (opcional)').fill('NS-FIC-0001');
    // La pantalla pinta el aviso en el cuadro siguiente: contar de inmediato da 0 en una máquina lenta (IT-316). Se espera y, si no
    // sale, se cuenta 0 y la comprobación falla.
    await c
      .locator('[data-aviso-serie]')
      .waitFor({ timeout: 5000 })
      .catch(() => {});
    R.avisoSerie = await c.locator('[data-aviso-serie]').count();
    await foto(c, 'E1-vehiculo-de-unidad');
    await c.getByRole('button', { name: 'Guardar vehículo' }).click();
    // Con una serie no estándar el panel queda abierto con el aviso del servidor (se guardó igual): se lee y se cierra.
    await c.locator('[data-advertencia-servidor]').waitFor();
    R.avisoServidor = limpio(await c.locator('[data-advertencia-servidor]').innerText());
    R.avisosDeSerieVisibles = await c
      .locator('[data-aviso-serie], [data-advertencia-servidor]')
      .count();
    await foto(c, 'E2-vehiculo-guardado');
    await cerrar(c);
  });

  // ---------------------------------------------------------------- F. En el mostrador
  async function abrirTurno() {
    await irA(k, 'Caja', 'Mi turno');
    await k.getByText('Abrir turno').first().waitFor();
    await k.locator('ui-selector [role=combobox]').first().click();
    await k.getByRole('option', { name: /C4/ }).click();
    await k.getByLabel('Fondo inicial').fill('500');
    await k.getByRole('button', { name: 'Abrir turno' }).click();
    await k.locator('[data-turno-abierto]').waitFor();
  }
  async function venderBuscando(clave, consulta, esperado, nombreProducto, total) {
    await irA(k, 'Venta');
    await k.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
    await k.keyboard.press('F2');
    const ms = await buscar(k, 'Buscar producto', consulta, esperado);
    R.latencias[clave] = ms;
    await k.locator('[data-resultados]').waitFor();
    R[clave] = {
      ms,
      resultados: limpio(await k.locator('[data-resultados]').innerText()),
    };
    await foto(k, `F-${clave}-resultados`);
    await k.getByRole('button', { name: 'Agregar ' + nombreProducto, exact: true }).click();
    await k.waitForFunction(
      (t) => document.querySelector('[data-total-venta]')?.textContent.includes(t),
      total,
    );
    R[clave].total = limpio(await k.locator('[data-total-venta]').innerText());
    await k.keyboard.press('F9');
    await k.locator('.cobro').waitFor();
    await k.waitForTimeout(400);
    const campo = k.locator('[data-forma="efectivo"] input');
    await campo.fill('200');
    await k.locator('[data-cambio]').waitFor();
    await campo.press('Enter');
    await k.locator('.cobro [data-registrado]').waitFor();
    R[clave].cambio = limpio(await k.locator('[data-cambio-registrado]').innerText());
    await foto(k, `F-${clave}-cobrado`);
    await k.locator('.cobro [data-nueva-venta]').click();
  }

  await paso('F. Abrir turno y vender buscando por un número alterno', async () => {
    await abrirTurno();
    await venderBuscando(
      'ventaPorAlterno',
      'ALT 9981x',
      'Por su número alterno',
      'Balata delantera de prueba',
      '$116.00',
    );
  });
  await paso('F2. Vender buscando por un número equivalente', async () => {
    await venderBuscando(
      'ventaPorEquivalente',
      'BAL 200-b',
      'Por el número de parte',
      'Balata equivalente de prueba',
      '$98.00',
    );
  });

  // ---------------------------------------------------------------- G. La carga grande terminó mientras tanto
  await paso('G. La carga grande queda lista y se descarta sin tocar lo activo', async () => {
    await irA(c, 'Catálogo', 'Versiones del catálogo');
    await c.getByRole('button', { name: 'Descartar la versión 3' }).waitFor({ timeout: 90000 });
    R.listaDeVersiones = limpio(await texto(c, 3000));
    await foto(c, 'G1-versiones');
    await c.getByRole('button', { name: 'Descartar la versión 3' }).click();
    await c.getByLabel('Motivo').fill('Prueba ficticia de volumen');
    await c.getByRole('button', { name: 'Descartar versión', exact: true }).click();
    await c.getByRole('button', { name: 'Descartar la versión 3' }).waitFor({ state: 'detached' });
    R.trasDescartar = limpio(await texto(c, 3000));
  });

  // ---------------------------------------------------------------- H. Sin permiso de precio
  await paso(
    'H. Quien no tiene permiso de precio no lo ve en la búsqueda ni en la ficha',
    async () => {
      await irA(q, 'Catálogo', 'Buscar partes');
      await q.getByLabel('Buscar parte', { exact: true }).waitFor();
      await buscar(q, 'Buscar parte', 'ALT 9981x', 'BAL-001');
      await q.waitForTimeout(500);
      R.sinPrecioBusqueda = limpio(await texto(q, 4000));
      await foto(q, 'H1-sin-precio');
      await q.getByRole('button', { name: 'Ver la ficha de Balata delantera de prueba' }).click();
      await q.locator('[data-ficha]').waitFor();
      await q.waitForTimeout(600);
      R.sinPrecioFicha = limpio(await q.locator('[data-ficha]').innerText());
      await foto(q, 'H2-ficha-sin-precio');
    },
  );
}
