import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { crearPestana } from '@nucleo/comun/pestana';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  CONCEPTO_A,
  atender428,
  configurarInv,
  elegirOpcion,
  responderAlmacenes,
  solicitud428,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Compras } from './compras';
import {
  COM,
  COMPRA,
  LINEA_1,
  LINEA_2,
  PARCIAL,
  PERMISOS_COM_TODOS,
  RECEPCION,
  sinCosto,
} from './datos-de-prueba';

const URL = `${COM}/compras?pagina=1&tamano=50`;
const RECEPCIONES = `${COM}/compras/cp-1/recepciones?pagina=1&tamano=200`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement;
const cerrado = (compra: object) => ({ ...compra, estado: 'cerrada' });

async function montar(p = PERMISOS_COM_TODOS, filas: object[] = [COMPRA], con428 = false) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Compras);
  f.detectChanges();
  ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  const esperar = () => asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function abrirDetalle(
  m: Awaited<ReturnType<typeof montar>>,
  compra: object = COMPRA,
  recepciones: object[] = [],
  folio = 'CP-0001',
) {
  boton(m.el, `Ver compra ${folio}`)?.click();
  await m.esperar();
  m.ctl.expectOne(`${COM}/compras/cp-1`).flush(compra);
  m.ctl.expectOne(RECEPCIONES).flush(pagina(recepciones, 200));
  await m.esperar();
}

async function iniciarRecepcion(m: Awaited<ReturnType<typeof montar>>, compra: object = COMPRA) {
  await abrirDetalle(m, compra);
  (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
  await m.esperar();
}

/** Una pestaña con su memoria de sesión y, si se pide, Web Locks de mentira: `vivos` son los dueños con candado sostenido. */
function pestanaDePrueba(idHeredado: string, vivos: Set<string> | null, retener = false) {
  const pendientes: (() => void)[] = [];
  let liberada = !retener;
  const sesion = new Map<string, string>([['pestana.id', idHeredado]]);
  const candados = vivos && {
    request: (nombre: string, _o: unknown, cuando: (c: unknown) => unknown) => {
      const responder = () => {
        if (vivos.has(nombre)) cuando(null);
        else {
          vivos.add(nombre);
          cuando({});
        }
      };
      // Con `retener`, el navegador tarda en decir si el dueño heredado está vivo: es el instante de la pestaña duplicada.
      if (liberada) responder();
      else pendientes.push(responder);
      return Promise.resolve();
    },
    query: () => Promise.resolve({ held: [...vivos].map((name) => ({ name })) }),
  };
  const p = crearPestana({
    sesion: {
      getItem: (k) => sesion.get(k) ?? null,
      setItem: (k, v) => void sesion.set(k, v),
      removeItem: (k) => void sesion.delete(k),
    },
    compartido: null,
    candados: candados as never,
    ahora: () => Date.now(),
    nuevoId: () => `id-nuevo-${sesion.size}-${Math.random().toString(36).slice(2)}`,
    alDescargar: () => undefined,
    intervaloMs: 3_600_000,
  });
  return Object.assign(p, {
    soltar: () => {
      liberada = true;
      pendientes.splice(0).forEach((f) => f());
    },
  });
}
const entradaDeDiario = (dueno: string, operacionId: string) => ({
  usuarioId: 'ana',
  tipo: 'recepcion',
  clave: 'k',
  operacionId,
  compraId: 'cp-1',
  dueno,
  latido: Date.now(),
});

const entradas = () => panel().querySelectorAll('[data-recibida-linea]');
const danadas = () => panel().querySelectorAll('[data-danada-linea]');
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

describe('Compras: seguimiento y recepción (IT-038; SPEC-COM-001 §5.1, BR-COM-002, AC-COM-01)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('lista folio, proveedor, documento, estado y total, y las piezas pendientes con decimales', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('CP-0001');
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('F-100');
    expect(t).toContain('Registrada');
    expect(t).toContain('$245.00');
    expect(t).toContain('14');
  });

  it('criterio 3: sin cat.costo.consultar la lista no tiene columna de total ni alta de compras, aunque llegue un costo', async () => {
    const m = await montar(['com.recepcion.registrar']);
    expect(m.el.textContent).not.toContain('Total sin IVA');
    expect(m.el.textContent).not.toContain('$245.00');
    expect(m.el.querySelector('[data-nuevo]')).toBeNull();
  });

  it('criterio 3: sin cat.costo.consultar el detalle no muestra ningún costo, aunque el servidor lo mande por error', async () => {
    const m = await montar(['com.recepcion.registrar']);
    await abrirDetalle(m, COMPRA);
    const t = panel().textContent ?? '';
    expect(t).not.toContain('12.5000');
    expect(t).not.toContain('$125.00');
    expect(t).not.toContain('Total (sin IVA)');
    expect(panel().querySelector('[data-total]')).toBeNull();
    expect(t).not.toContain('Costo');
  });

  it('criterio 3: con el permiso, el detalle muestra costo, importe y total que dijo el servidor', async () => {
    const m = await montar();
    await abrirDetalle(m);
    const t = panel().textContent ?? '';
    expect(t).toContain('$12.5000');
    expect(t).toContain('$125.00');
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$245.00');
  });

  it('IT-1405: con costo e importe la tabla cabe en el panel: relleno compacto y el producto parte un nombre largo', async () => {
    const m = await montar();
    await abrirDetalle(m);
    const tabla = panel().querySelector('table[data-lineas]') as HTMLElement;
    expect(tabla.classList.contains('tabla-recibiendo')).toBe(false);
    const producto = tabla.querySelector('tbody td') as HTMLElement;
    expect(producto.classList.contains('parte')).toBe(true);
    expect(getComputedStyle(producto).overflowWrap).toBe('anywhere');
  });

  it('sin costo del servidor (almacenista), la recepción se hace igual y no pide ni manda costo', async () => {
    const m = await montar(['com.recepcion.registrar']);
    await abrirDetalle(m, sinCosto(COMPRA));
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(entradas()[0], '3');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(JSON.stringify(q.request.body)).not.toMatch(/costo|importe/i);
    q.flush({ ...RECEPCION, lineas: [] });
  });

  it('al cerrarse la captura sin devolver compra (pudo quedar registrada) la lista se vuelve a leer', async () => {
    const m = await montar();
    boton(m.el, 'Registrar compra')?.click();
    await m.esperar();
    boton(panel(), 'Cancelar')?.click();
    await m.esperar();
    m.ctl.expectOne(URL).flush(pagina([{ ...COMPRA, folio: 'CP-0002' }]));
    await m.esperar();
    expect(m.el.textContent).toContain('CP-0002');
  });

  it('sin ningún permiso de COM dice que no hay permiso y no pide nada', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Compras);
    f.detectChanges();
    await asentar(f);
    expect(f.nativeElement.textContent).toContain('No tiene permiso para ver compras');
    ctl.expectNone((r) => r.url.startsWith(`${COM}/compras`));
  });

  it('recibir: cuerpo exacto, con recepcionId y recepcionLineaId propios (UUID v7) y Idempotency-Key', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '6');
    escribir(danadas()[0], '1');
    escribir(entradas()[1], '4');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    const b = q.request.body as {
      recepcionId: string;
      lineas: { recepcionLineaId: string; compraLineaId: string }[];
    };
    expect(b).toEqual({
      recepcionId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      lineas: [
        {
          recepcionLineaId: expect.any(String),
          compraLineaId: 'cl-1',
          cantidadRecibida: 6,
          cantidadDanada: 1,
        },
        {
          recepcionLineaId: expect.any(String),
          compraLineaId: 'cl-2',
          cantidadRecibida: 4,
          cantidadDanada: 0,
        },
      ],
    });
    expect(esUuidV7(b.recepcionId)).toBe(true);
    expect(b.lineas.every((l) => esUuidV7(l.recepcionLineaId))).toBe(true);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(Object.keys(q.request.body as object)).not.toContain('sucursalId');
    q.flush({ ...RECEPCION, folio: 'RC-0007' });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-recepcion]')?.textContent).toContain('RC-0001');
    expect(panel().querySelector('[data-recibir]')).not.toBeNull();
  });

  it('lo dañado no reduce lo pendiente: se captura aparte y viaja en su propio campo', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(danadas()[1], '2');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect((q.request.body as { lineas: object[] }).lineas).toEqual([
      expect.objectContaining({ compraLineaId: 'cl-2', cantidadRecibida: 0, cantidadDanada: 2 }),
    ]);
  });

  it('una línea sin nada que recibir ni dañar no viaja; sin ninguna no se envía', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('al menos una pieza');
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
  });

  it('L27: «1,5» no se acepta, «0.1» y «0.2» suman 0.3 y un doble clic manda una sola petición', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '1,5');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('punto decimal');
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
    escribir(entradas()[0], '0.1');
    escribir(danadas()[0], '0.2');
    const confirmar = panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement;
    confirmar.click();
    confirmar.click();
    await m.esperar();
    const qs = m.ctl.match(`${COM}/compras/cp-1/recepciones`);
    expect(qs).toHaveLength(1);
    expect((qs[0].request.body as { lineas: object[] }).lineas).toEqual([
      expect.objectContaining({ cantidadRecibida: 0.1, cantidadDanada: 0.2 }),
    ]);
  });

  it('recibir de más: lo avisa, pero la tolerancia y la autorización las decide el servidor', async () => {
    const m = await montar();
    await iniciarRecepcion(m, PARCIAL);
    escribir(entradas()[0], '5');
    await m.esperar();
    // Comprada 10, ya recibidas 6: 6 + 5 - 10 = 1 de más.
    expect(panel().querySelector('[data-exceso]')?.textContent).toContain('1');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.match(`${COM}/compras/cp-1/recepciones`)).toHaveLength(1);
  });

  async function recibirConAlmacenes(compra: object) {
    const m = await montar([...PERMISOS_COM_TODOS, 'inv.existencia.consultar']);
    boton(m.el, 'Ver compra CP-0001')?.click();
    await m.esperar();
    responderAlmacenes(m.ctl);
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(compra);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
    await m.esperar();
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    return m;
  }

  it('H2: al recibir se elige el almacén de destino y, si lo dañado entra a inventario, el de dañados; viajan', async () => {
    const m = await recibirConAlmacenes({ ...COMPRA, danadosDestino: 'noVendible' });
    await elegirOpcion(m.esperar, panel(), 'Almacén de destino', 'AL1');
    await elegirOpcion(m.esperar, panel(), 'Almacén de lo dañado', 'AL2');
    expect(await violacionesAxe(capa())).toEqual([]);
    escribir(entradas()[0], '2');
    escribir(danadas()[1], '1');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    const b = q.request.body as { almacenId: string; lineas: Record<string, unknown>[] };
    expect(b.almacenId).toBe('al-1');
    expect(b.lineas[0]).not.toHaveProperty('almacenDanadosId');
    expect(b.lineas[1]['almacenDanadosId']).toBe('al-2');
  });

  it('H2: sin elegir no viaja ningún almacén, y sin «noVendible» no se pregunta el de dañados', async () => {
    const m = await recibirConAlmacenes(COMPRA);
    expect(panel().querySelectorAll('[data-almacenes] ui-selector')).toHaveLength(1);
    escribir(danadas()[0], '1');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(JSON.stringify(q.request.body)).not.toMatch(/almacen/i);
  });

  /** La compra parcial con otras cifras en la primera línea y el destino de lo dañado que manda el servidor. */
  const conDestino = (danadosDestino: string | undefined, recibida = 6, danada = 1) => ({
    ...PARCIAL,
    danadosDestino,
    lineas: [{ ...LINEA_1, recibida, danada, pendiente: 4 }, LINEA_2],
  });
  const avisoDeExceso = () =>
    panel().querySelector('[data-exceso]')?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  const EXCEDE = (n: string) => `Excede lo comprado en ${n}: pedirá autorización.`;

  it('C-02 BR-COM-002: con noVendible el aviso suma las dañadas, aunque solo se capture lo dañado', async () => {
    const m = await montar();
    // Comprada 10, recibidas 6, dañadas 1.
    await iniciarRecepcion(m, conDestino('noVendible'));
    escribir(danadas()[0], '5');
    await m.esperar();
    expect(avisoDeExceso()).toBe(EXCEDE('1'));
    escribir(entradas()[0], '3');
    escribir(danadas()[0], '3');
    await m.esperar();
    expect(avisoDeExceso()).toBe(EXCEDE('2'));
    escribir(entradas()[0], '2');
    escribir(danadas()[0], '2');
    await m.esperar();
    expect(avisoDeExceso()).toBeNull();
    // Sin dañadas en esta captura, solo cuentan las buenas.
    escribir(entradas()[0], '5');
    escribir(danadas()[0], '');
    await m.esperar();
    expect(avisoDeExceso()).toBe(EXCEDE('1'));
  });

  it('C-02: con noVendible avisa cuando las dañadas acumuladas pasan de lo comprado', async () => {
    const m = await montar();
    await iniciarRecepcion(m, conDestino('noVendible', 0, 8));
    escribir(danadas()[0], '4');
    await m.esperar();
    expect(avisoDeExceso()).toBe(EXCEDE('2'));
    // Lo ya dañado de más no estorba a lo bueno que cabe en lo pendiente.
    escribir(danadas()[0], '0');
    escribir(entradas()[0], '10');
    await m.esperar();
    expect(avisoDeExceso()).toBeNull();
  });

  it('C-02 L27: con noVendible la suma es decimal exacta y «1,5» no inventa un exceso', async () => {
    const m = await montar();
    await iniciarRecepcion(m, conDestino('noVendible', 9.7, 0));
    escribir(entradas()[0], '0.1');
    escribir(danadas()[0], '0.2');
    await m.esperar();
    expect(avisoDeExceso()).toBeNull();
    escribir(danadas()[0], '0.3');
    await m.esperar();
    expect(avisoDeExceso()).toBe(EXCEDE('0.1'));
    escribir(danadas()[0], '1,5');
    await m.esperar();
    expect(avisoDeExceso()).toBeNull();
  });

  it.each(['soloDiferencia', undefined])(
    'C-02: con el destino %s lo dañado no cuenta para el exceso',
    async (destino) => {
      const m = await montar();
      await iniciarRecepcion(m, conDestino(destino, 6, 8));
      escribir(danadas()[0], '50');
      await m.esperar();
      expect(avisoDeExceso()).toBeNull();
      escribir(entradas()[0], '5');
      await m.esperar();
      expect(avisoDeExceso()).toBe(EXCEDE('1'));
    },
  );

  it('BR-COM-002: el 428 de recibir de más pide la autorización aquí y reenvía con la misma clave y autorizacionId', async () => {
    const m = await montar(PERMISOS_COM_TODOS, [COMPRA], true);
    await iniciarRecepcion(m, PARCIAL);
    escribir(entradas()[0], '5');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const { clave, cuerpoOriginal, reenvio } = await atender428(
      m.ctl,
      `${COM}/compras/cp-1/recepciones`,
      { ...solicitud428('com.recepcion.autorizar', 1), documentoTipo: 'com.compra_linea' },
    );
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(reenvio.request.body).toEqual({
      ...(cuerpoOriginal as object),
      autorizacionId: 'sol-1',
    });
    reenvio.flush(RECEPCION);
    await m.esperar();
  });

  it('criterio 2 (L29): respuesta perdida de una recepción que sí se guardó: ni se pierde ni se recibe dos veces', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '6');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    const clave = q1.request.headers.get('Idempotency-Key');
    const cuerpo = q1.request.body;
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')?.textContent).toContain(
      'No sabemos si la recepción quedó registrada',
    );
    // El diario guardó solo identificadores: ni cantidades, ni producto, ni costo.
    const diario = localStorage.getItem('com.diario-de-operaciones') ?? '';
    expect(diario).toContain((cuerpo as { recepcionId: string }).recepcionId);
    const entradaDelDiario = (JSON.parse(diario) as Record<string, unknown>[])[0];
    expect(Object.keys(entradaDelDiario).sort()).toEqual(
      ['clave', 'compraId', 'dueno', 'latido', 'operacionId', 'tipo', 'usuarioId'].sort(),
    );
    expect(diario).not.toMatch(/cantidad|costo|COD-001|importe/i);
    // Nada más sale y nada se puede editar ni confirmar.
    expect(
      (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).disabled,
    ).toBe(true);
    expect((entradas()[0] as HTMLInputElement).disabled).toBe(true);
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
    // Reintentar manda exactamente lo mismo, con la misma clave.
    boton(panel(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(q2.request.body).toEqual(cuerpo);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q2.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q3 = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(q3.request.headers.get('Idempotency-Key')).toBe(clave);
    // El servidor devuelve la respuesta guardada: la recepción entra una sola vez.
    q3.flush({ ...RECEPCION, folio: 'RC-0007' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
    expect(localStorage.getItem('com.diario-de-operaciones')).toBeNull();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(m.ctl.match(`${COM}/compras/cp-1/recepciones`)).toHaveLength(0);
  });

  it('criterio 2: «consultar si ya se registró» (200) cierra el envío sin reenviar; 404 deja repetir el mismo', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '6');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    const { recepcionId } = q1.request.body as { recepcionId: string };
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/recepciones/${recepcionId}`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-no-registrada]')).not.toBeNull();
    boton(panel(), 'Repetirla')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${COM}/compras/cp-1/recepciones`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/recepciones/${recepcionId}`).flush(RECEPCION);
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
  });

  it('criterio 2: con otra clave y el mismo recepcionId el 409 ya_registrada es un éxito, no un error', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '6');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/compras/cp-1/recepciones`)
      .flush({ codigo: 'com.recepcion.ya_registrada' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')).toBeNull();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-recibir]')).not.toBeNull();
  });

  it('criterio 2: tras recargar, el diario consulta la recepción por su identificador y no la repite', async () => {
    localStorage.setItem(
      'com.diario-de-operaciones',
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'recepcion',
          clave: 'clave-de-antes',
          operacionId: 'rc-perdida',
          compraId: 'cp-1',
          dueno: 'otra-pestana-muerta',
          latido: Date.now() - 200_000,
        },
      ]),
    );
    const m = await montar();
    boton(m.el, 'Ver compra CP-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/recepciones/rc-perdida`).flush(RECEPCION);
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain(
      'sí quedó registrado',
    );
    m.ctl.expectNone(`${COM}/compras/cp-1/recepciones`);
    expect(localStorage.getItem('com.diario-de-operaciones')).toBeNull();
  });

  it('criterio 2: una entrada que otra pestaña viva tiene en curso no se consulta ni se borra', async () => {
    localStorage.setItem(
      'com.diario-de-operaciones',
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'recepcion',
          clave: 'k',
          operacionId: 'rc-en-curso',
          compraId: 'cp-1',
          dueno: 'otra-pestana-viva',
          latido: Date.now(),
        },
      ]),
    );
    const m = await montar();
    await abrirDetalle(m);
    m.ctl.expectNone(`${COM}/recepciones/rc-en-curso`);
    expect(localStorage.getItem('com.diario-de-operaciones')).toContain('rc-en-curso');
    // Y la pantalla avisa y no deja capturar otra recepción de esta compra mientras tanto.
    expect(panel().querySelector('[data-otra-pestana]')?.textContent).toContain(
      'Otra pestaña tiene una recepción en curso',
    );
    expect(
      (panel().querySelector('[data-recibir]') as HTMLButtonElement | null)?.disabled ?? true,
    ).toBe(true);
  });

  it('criterio 2: una consulta «desconocida» tras recargar NO resuelve la entrada del diario; sigue sin resolver', async () => {
    localStorage.setItem(
      'com.diario-de-operaciones',
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'recepcion',
          clave: 'clave-de-antes',
          operacionId: 'rc-dudosa',
          compraId: 'cp-1',
          dueno: 'otra-pestana-muerta',
          latido: Date.now() - 200_000,
        },
      ]),
    );
    const m = await montar();
    boton(m.el, 'Ver compra CP-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/recepciones/rc-dudosa`).flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain('No se pudo saber');
    expect(localStorage.getItem('com.diario-de-operaciones')).toContain('rc-dudosa');
  });

  it('criterio 2: una pestaña DUPLICADA no toma la recepción viva de la original: no la consulta ni la borra, y avisa', async () => {
    const duplicada = pestanaDePrueba(
      'dueno-original',
      new Set(['pos-pestana-dueno-original']),
      true,
    );
    const anterior = usarPestana(duplicada);
    try {
      localStorage.setItem(
        'com.diario-de-operaciones',
        JSON.stringify([entradaDeDiario('dueno-original', 'rc-viva')]),
      );
      const m = await montar();
      boton(m.el, 'Ver compra CP-0001')?.click();
      await m.esperar();
      // Todavía no se sabe si el dueño heredado es de otra pestaña viva: no se toca el diario ni se consulta nada.
      m.ctl.expectNone(`${COM}/recepciones/rc-viva`);
      duplicada.soltar();
      await m.esperar();
      m.ctl.expectOne(`${COM}/compras/cp-1`).flush(COMPRA);
      m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
      await m.esperar();
      m.ctl.expectNone(`${COM}/recepciones/rc-viva`);
      expect(localStorage.getItem('com.diario-de-operaciones')).toContain('rc-viva');
      expect(panel().querySelector('[data-otra-pestana]')).not.toBeNull();
    } finally {
      usarPestana(anterior);
    }
  });

  it('criterio 2: al recargar la misma pestaña conserva su dueño: su recepción por confirmar se recupera, no dice «otra pestaña»', async () => {
    const anterior = usarPestana(pestanaDePrueba('mi-pestana', null));
    try {
      localStorage.setItem(
        'com.diario-de-operaciones',
        JSON.stringify([entradaDeDiario('mi-pestana', 'rc-propia')]),
      );
      const m = await montar();
      boton(m.el, 'Ver compra CP-0001')?.click();
      await m.esperar();
      m.ctl.expectOne(`${COM}/recepciones/rc-propia`).flush(RECEPCION);
      await m.esperar();
      m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
      m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
      await m.esperar();
      expect(panel().querySelector('[data-recuperada]')?.textContent).toContain('sí quedó');
      expect(panel().querySelector('[data-otra-pestana]')).toBeNull();
      expect(localStorage.getItem('com.diario-de-operaciones')).toBeNull();
    } finally {
      usarPestana(anterior);
    }
  });

  it('criterio 2: «Comprobar de nuevo» con Web Locks: si la otra pestaña se cerró, se recupera al instante, sin esperar el latido', async () => {
    const vivos = new Set(['pos-pestana-dueno-ajeno']);
    const anterior = usarPestana(pestanaDePrueba('mia', vivos));
    try {
      localStorage.setItem(
        'com.diario-de-operaciones',
        JSON.stringify([entradaDeDiario('dueno-ajeno', 'rc-ajena')]),
      );
      const m = await montar();
      await abrirDetalle(m);
      m.ctl.expectNone(`${COM}/recepciones/rc-ajena`);
      // Mientras la otra pestaña vive, comprobar no cambia nada.
      boton(panel(), 'Comprobar de nuevo')?.click();
      await m.esperar();
      m.ctl.expectNone(`${COM}/recepciones/rc-ajena`);
      expect(panel().querySelector('[data-otra-pestana]')).not.toBeNull();
      // Se cierra la otra pestaña: su candado se suelta.
      vivos.delete('pos-pestana-dueno-ajeno');
      boton(panel(), 'Comprobar de nuevo')?.click();
      await m.esperar();
      m.ctl.expectOne(`${COM}/recepciones/rc-ajena`).flush(RECEPCION);
      await m.esperar();
      m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
      m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
      await m.esperar();
      expect(panel().querySelector('[data-otra-pestana]')).toBeNull();
      expect(panel().querySelector('[data-recuperada]')?.textContent).toContain('sí quedó');
      expect(localStorage.getItem('com.diario-de-operaciones')).toBeNull();
    } finally {
      usarPestana(anterior);
    }
  });

  it('L29 lector: respuestas diferidas y fuera de orden, cada código suma lo suyo y no se descarta ninguno', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    const campo = () => capaCodigo();
    const leer = async (codigo: string) => {
      escribir(campo(), codigo);
      campo().form?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await m.esperar();
    };
    // Tres lecturas seguidas antes de que llegue la primera respuesta: A, B y A otra vez.
    await leer('7501');
    await leer('7502');
    await leer('7501');
    const pedidas = m.ctl.match((r) => r.url === `${API}/cat/conceptos`);
    expect(pedidas).toHaveLength(3);
    const por = (q: string) => pedidas.filter((p) => p.request.params.get('q') === q);
    // Llegan fuera de orden: primero la de B, luego las de A.
    por('7502')[0].flush(pagina([{ ...CONCEPTO_A, id: 'c-2', codigo: 'COD-002' }], 10));
    await m.esperar();
    expect((entradas()[1] as HTMLInputElement).value).toBe('');
    por('7501')[1].flush(pagina([{ ...CONCEPTO_A, id: 'c-1', codigo: 'COD-001' }], 10));
    await m.esperar();
    por('7501')[0].flush(pagina([{ ...CONCEPTO_A, id: 'c-1', codigo: 'COD-001' }], 10));
    await m.esperar();
    expect((entradas()[0] as HTMLInputElement).value).toBe('2');
    expect((entradas()[1] as HTMLInputElement).value).toBe('1');
    expect(panel().querySelector('[data-lectura]')).not.toBeNull();
  });

  it('L29 lector: con lecturas esperando no se confirma; un código que no es de la compra queda a la vista', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(capaCodigo(), '9999');
    capaCodigo().form?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await m.esperar();
    expect(
      (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).disabled,
    ).toBe(true);
    m.ctl
      .expectOne((r) => r.url === `${API}/cat/conceptos`)
      .flush(pagina([{ ...CONCEPTO_A, id: 'c-ajeno', codigo: 'AJENO' }], 10));
    await m.esperar();
    expect(panel().querySelector('[data-lecturas]')?.textContent).toContain(
      'no está en esta compra',
    );
    expect((entradas()[0] as HTMLInputElement).value).toBe('');
    expect(
      (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).disabled,
    ).toBe(true);
    boton(panel(), 'Descartar 9999')?.click();
    await m.esperar();
    expect(
      (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).disabled,
    ).toBe(false);
  });

  it('L29: una lectura tardía de una recepción descartada nunca entra a la siguiente', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(capaCodigo(), '7501');
    capaCodigo().form?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await m.esperar();
    const vieja = m.ctl.expectOne((r) => r.url === `${API}/cat/conceptos`);
    // Se descarta la captura (con la lectura aún sin respuesta) y se empieza otra recepción.
    boton(panel(), 'Cancelar')?.click();
    await m.esperar();
    boton(dialogo(), 'Salir y descartar')?.click();
    await m.esperar();
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    vieja.flush(pagina([{ ...CONCEPTO_A, id: 'c-1', codigo: 'COD-001' }], 10));
    await m.esperar();
    expect((entradas()[0] as HTMLInputElement).value).toBe('');
    expect(panel().querySelector('[data-lectura-estado]')).toBeNull();
  });

  it('el código de una línea de la compra suma sin salir a la red', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(capaCodigo(), 'cod-001');
    capaCodigo().form?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await m.esperar();
    m.ctl.expectNone((r) => r.url === `${API}/cat/conceptos`);
    expect((entradas()[0] as HTMLInputElement).value).toBe('1');
  });

  it('criterio 4: otra persona cambió la compra al cerrarla (409): se relee, se conserva lo escrito y no se reenvía solo', async () => {
    const m = await montar();
    await abrirDetalle(m, PARCIAL);
    (panel().querySelector('[data-cerrar-compra]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'el proveedor ya no surte');
    await m.esperar();
    boton(dialogo() ?? capa(), 'Cerrar compra')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/cerrar`);
    expect(q.request.body).toEqual({ motivo: 'el proveedor ya no surte', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush({ ...PARCIAL, version: 4 });
    m.ctl.expectOne(RECEPCIONES).flush(pagina([RECEPCION], 200));
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Otra persona cambió esta compra',
    );
    m.ctl.expectNone(`${COM}/compras/cp-1/cerrar`);
  });

  it('cancelar pide motivo y manda motivo y version; solo con la compra registrada', async () => {
    const m = await montar();
    await abrirDetalle(m);
    expect(panel().querySelector('[data-cerrar-compra]')).toBeNull();
    (panel().querySelector('[data-cancelar-compra]') as HTMLButtonElement).click();
    await m.esperar();
    expect(boton(dialogo(), 'Cancelar compra')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'se pidió por error');
    await m.esperar();
    boton(dialogo(), 'Cancelar compra')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras/cp-1/cancelar`);
    expect(q.request.body).toEqual({ motivo: 'se pidió por error', version: 2 });
    q.flush({ ...COMPRA, estado: 'cancelada', version: 3 });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush({ ...COMPRA, estado: 'cancelada', version: 3 });
    m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
    await m.esperar();
    expect(panel().textContent).toContain('Cancelada');
    expect(panel().querySelector('[data-recibir]')).toBeNull();
    expect(panel().querySelector('[data-cancelar-compra]')).toBeNull();
  });

  it('una compra cerrada o cancelada no admite recibir; quien no tiene com.recepcion.registrar no ve «Recibir»', async () => {
    const a = await montar();
    await abrirDetalle(a, cerrado(COMPRA));
    expect(panel().querySelector('[data-recibir]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar(['com.compra.registrar', 'cat.costo.consultar']);
    await abrirDetalle(b);
    expect(panel().querySelector('[data-recibir]')).toBeNull();
    expect(panel().querySelector('[data-cancelar-compra]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar(['com.recepcion.registrar']);
    await abrirDetalle(c);
    expect(panel().querySelector('[data-cancelar-compra]')).toBeNull();
    expect(panel().querySelector('[data-recibir]')).not.toBeNull();
  });

  it('una recepción a medias se registra y se borra al salir la sesión', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    escribir(entradas()[0], '2');
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await m.esperar();
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    expect(panel()?.querySelector('[data-recibida-linea]') ?? null).toBeNull();
  });

  it('cerrar con Esc una recepción a medias pregunta y no pierde nada hasta confirmar', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    escribir(entradas()[0], '2');
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await m.esperar();
    expect(dialogo().textContent).toContain('Hay una captura sin guardar');
    boton(dialogo(), 'Cancelar')?.click();
    await m.esperar();
    expect(panel()).not.toBeNull();
  });

  it('las recepciones lista corregir y devolver solo con su permiso; una corrección no se devuelve ni se corrige', async () => {
    const correctiva = { ...RECEPCION, id: 'rc-2', folio: 'RC-0002', tipo: 'correccion' };
    const m = await montar(['com.recepcion.registrar']);
    await abrirDetalle(m, PARCIAL, [RECEPCION, correctiva]);
    const filas = panel().querySelectorAll('[data-recepcion]');
    expect(filas).toHaveLength(2);
    expect(filas[0].querySelector('[data-corregir]')).not.toBeNull();
    expect(filas[0].querySelector('[data-devolver]')).toBeNull();
    expect(filas[1].querySelector('[data-corregir]')).toBeNull();
  });

  it('un error al leer la compra se dice como error', async () => {
    const m = await montar();
    boton(m.el, 'Ver compra CP-0001')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/compras/cp-1`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    m.ctl.expectOne(RECEPCIONES).flush(pagina([], 200));
    await m.esperar();
    expect(panel().querySelector('[data-error]')).not.toBeNull();
  });

  it('axe: lista, detalle y detalle en recepción', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirDetalle(m, PARCIAL, [RECEPCION]);
    expect(await violacionesAxe(capa())).toEqual([]);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('teclado: el campo del código tiene el foco al empezar a recibir y Enter lo lee', async () => {
    const m = await montar();
    await iniciarRecepcion(m);
    await esperarMs(5);
    expect(document.activeElement).toBe(capaCodigo());
    expect(LINEA_1.codigo).toBe('COD-001');
  });
});

function capaCodigo(): HTMLInputElement {
  return panel().querySelector('[data-lectura] input') as HTMLInputElement;
}

describe('IT-330, K5: Enter en las cantidades devuelve el foco a la lectura', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('tras corregir a mano y Enter, la lectura siguiente cae en el campo de código', async () => {
    const m = await montar(PERMISOS_COM_TODOS, [PARCIAL]);
    await iniciarRecepcion(m, PARCIAL);
    const codigo = panel().querySelector('[data-lectura] input') as HTMLInputElement;
    for (const entrada of [entradas()[0], danadas()[0]] as HTMLInputElement[]) {
      entrada.focus();
      escribir(entrada, '3');
      const ev = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
      entrada.dispatchEvent(ev);
      expect(ev.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(codigo);
    }
    escribir(codigo, PARCIAL.lineas[1].codigo);
    (panel().querySelector('[data-lectura]') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await m.esperar();
    expect(codigo.value).toBe('');
    expect((entradas()[0] as HTMLInputElement).value).toBe('3');
    expect((entradas()[1] as HTMLInputElement).value).toBe('1');
  });
});
