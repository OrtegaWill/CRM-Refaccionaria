import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { SuperposicionServicio } from '@ui';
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
  respuestaDeInicio,
  responderPermisos,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, FORMA_EFECTIVO, POS, configurarVen, responderFormas } from '../../pruebas/ven';
import { mostrarFecha } from '../ter-cat/comun';
import { ControladorDeCobro } from './cobro';
import { Pendientes } from './pendientes';

const URL = `${POS}/pendientes-cobro?pagina=1&tamano=50`;
const DOC = {
  documentoTipo: 'ven.documento',
  documentoId: 'doc-1',
  folio: 'A-000777',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-2', nombre: 'Vendedor de prueba' },
  total: 500,
  saldoPorPagar: 500,
  creadoEn: '2026-12-02T09:30:00-06:00',
  origenTipo: 'ven.documento',
};

async function montar(p = ['pos.cobro.registrar']) {
  const ctl = configurarVen();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Pendientes);
  f.detectChanges();
  if (p.includes('pos.cobro.registrar')) ctl.expectOne(URL).flush(pagina([DOC]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

async function abrirCobro(m: M) {
  boton(m.el, 'Cobrar A-000777')?.click();
  await asentar(m.f);
  responderFormas(m.ctl);
  await asentar(m.f);
}
/** Lo que ve la terminal al consultar la salud del servidor de sucursal. */
async function servidor(m: M, hay: boolean) {
  void TestBed.inject(ConexionServicio).verificar();
  const q = m.ctl.expectOne(`${API}/core/salud`);
  if (hay) q.flush({ estado: 'ok', servidor: 's', baseDatos: 'ok' });
  else q.error(new ProgressEvent('error'));
  await asentar(m.f);
}
const enviar = async (m: M) => {
  (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
  await asentar(m.f);
};

describe('Pendientes de cobro (IT-033; SPEC-POS-001 §5.1, criterios 3 y 4)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('lista los documentos que otra persona dejó, con folio, cliente, quién los dejó y el saldo', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('A-000777');
    expect(t).toContain('Vendedor de prueba');
    expect(t).toContain('$500.00');
  });

  it('IT-054: la columna de acciones pesa 3 para que «Cobrar» y «Saldo a favor» no queden cortados a 1280 px', async () => {
    const m = await montar();
    const cols = (
      m.f.componentInstance as unknown as { columnas(): { clave: string; peso?: number }[] }
    ).columnas();
    expect(cols.find((c) => c.clave === 'acciones')?.peso).toBe(3);
  });

  it('sin permiso de cobrar lo dice y no pide nada', async () => {
    const m = await montar(['ven.venta.crear']);
    expect(m.el.textContent).toContain('No tienes permiso para cobrar');
  });

  it('CP-POS-55: al cerrar el cobro el foco no queda en body: vuelve a un control útil de la pantalla', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    (document.activeElement as HTMLElement | null)?.blur();
    await asentar(m.f);
    await new Promise((r) => setTimeout(r, 5));
    expect(document.activeElement).not.toBe(document.body);
    expect(m.el.contains(document.activeElement)).toBe(true);
  });

  it('CP-POS-55: cobrado el documento y con la lista vacía, el foco queda en el filtro, no en body', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    (document.activeElement as HTMLElement | null)?.blur();
    m.ctl.expectOne(URL).flush(pagina([]));
    await asentar(m.f);
    await new Promise((r) => setTimeout(r, 450));
    expect(m.el.contains(document.activeElement)).toBe(true);
    expect(document.activeElement?.tagName).toBe('INPUT');
  });

  it('CP-POS-55: si el foco sigue fuera de la pantalla (diálogo que sale) al cerrar, se reintenta hasta devolverlo', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    const fuera = document.createElement('button');
    document.body.appendChild(fuera);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    fuera.focus();
    await new Promise((r) => setTimeout(r, 450));
    fuera.focus();
    await new Promise((r) => setTimeout(r, 450));
    expect(m.el.contains(document.activeElement)).toBe(true);
    fuera.remove();
  });

  it('CP-POS-55: flujo real: cobrar completo y cerrar con el botón del cobro registrado deja el foco en la pantalla', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    escribir(campoPorEtiqueta(capa(), 'Efectivo'), '500');
    await asentar(m.f);
    await enviar(m);
    m.ctl.expectOne(`${POS}/cobros`).flush({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 500,
      cambio: 0,
      saldoPorPagar: 0,
      pagado: true,
      pagos: [],
      turnoId: 't-1',
    });
    await asentar(m.f);
    (capa().querySelector('[data-nueva-venta]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([]));
    await asentar(m.f);
    await new Promise((r) => setTimeout(r, 1200));
    expect(document.activeElement?.tagName, String(document.activeElement?.outerHTML)).toBe(
      'INPUT',
    );
  });

  it('CP-POS-55: si la pantalla se recreó al cerrar el cobro, el foco va al área de trabajo viva', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    const area = document.createElement('main');
    area.id = 'area-trabajo';
    area.innerHTML = '<input aria-label="nuevo filtro">';
    document.body.appendChild(area);
    m.el.remove();
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await new Promise((r) => setTimeout(r, 450));
    expect(document.activeElement).toBe(area.querySelector('input'));
    area.remove();
  });

  it('CP-POS-55 (IT-776e): omite candidatos ocultos, inert o aria-hidden y enfoca el filtro «Folio o cliente»', async () => {
    const m = await montar();
    document.body.appendChild(m.el);
    boton(m.el, 'Cobrar A-000777')?.focus();
    await abrirCobro(m);
    const antes = document.createElement('div');
    antes.innerHTML =
      '<input aria-label="oculto" style="display:none"><div inert><button>inerte</button></div>' +
      '<div aria-hidden="true"><button>velado</button></div><button tabindex="-1">sin tab</button>' +
      '<button style="visibility:hidden">invisible</button>';
    m.el.insertBefore(antes, m.el.firstChild);
    // El botón que abrió el cobro sigue en la fila, pero inerte mientras sale el diálogo.
    boton(m.el, 'Cobrar A-000777')?.parentElement?.setAttribute('inert', '');
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    (document.activeElement as HTMLElement | null)?.blur();
    await new Promise((r) => setTimeout(r, 450));
    const a = document.activeElement as HTMLInputElement;
    expect(a.closest('[inert], [aria-hidden="true"]')).toBeNull();
    expect(a.labels?.[0]?.textContent).toContain('Folio o cliente');
  });

  it('cobra en partes: POST /pos/cobros con el documento y los pagos; un cobro menor al saldo es válido', async () => {
    const m = await montar();
    await abrirCobro(m);
    escribir(campoPorEtiqueta(capa(), 'Efectivo'), '200');
    await asentar(m.f);
    await enviar(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect(q.request.body).toEqual({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      pagos: [{ pagoId: expect.any(String), formaPagoId: 'EFE', importe: 200 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 200,
      cambio: 0,
      saldoPorPagar: 300,
      pagado: false,
      pagos: [],
      turnoId: 't-1',
    });
    await asentar(m.f);
    expect(capa().textContent).toContain('Falta por cobrar $300.00');
  });

  it('criterio 4: la segunda caja ve que ya no hay saldo y quién cobró (cobradoPor, caja y cobradoEn del 422); no se registra nada', async () => {
    const m = await montar();
    await abrirCobro(m);
    await enviar(m);
    m.ctl.expectOne(`${POS}/cobros`).flush(
      {
        codigo: 'ven.documento.sin_saldo',
        saldoPorPagar: 0,
        cobradoPor: { id: 'u-9', nombre: 'Cajero de la otra caja' },
        caja: { id: 'cj-2', clave: 'C2', nombre: 'Caja dos' },
        cobradoEn: '2026-12-02T10:15:00-06:00',
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    // Ya no se consulta el comprobante para saber quién cobró: lo dice el error.
    m.ctl.expectNone((r) => r.url.includes('/comprobantes/'));
    for (const q of m.ctl.match(URL)) q.flush(pagina([]));
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-otra-caja]')?.textContent ?? '';
    expect(aviso).toContain('ya no tiene saldo');
    expect(aviso).toContain('Cajero de la otra caja');
    expect(aviso).toContain('Caja dos');
    // La pantalla muestra la hora en la zona local: lo esperado sale de la misma utilidad.
    expect(aviso).toContain(mostrarFecha('2026-12-02T10:15:00-06:00').slice(11));
    expect(aviso).toContain('$0.00');
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
  });

  it('la moneda sale del documento que manda el servidor, no de una constante', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([{ ...DOC, moneda: 'USD' }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('500.00 USD');
    boton(el, 'Cobrar A-000777')?.click();
    await asentar(f);
    responderFormas(ctl);
    await asentar(f);
    expect(capa().querySelector('[data-total]')?.textContent).toContain('500.00 USD');
  });

  it('respuesta perdida al cobrar un documento: reintenta con la misma clave y consulta el pago por su id', async () => {
    const m = await montar();
    await abrirCobro(m);
    await enviar(m);
    const original = m.ctl.expectOne(`${POS}/cobros`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const otra = m.ctl.expectOne(`${POS}/cobros`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      original.request.headers.get('Idempotency-Key'),
    );
    expect(otra.request.body).toEqual(original.request.body);
    otra.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-consultar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const pagoId = original.request.body.pagos[0].pagoId;
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({
      pagoId,
      formaPagoId: 'EFE',
      importe: 500,
      cambio: 0,
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
    });
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(capa().textContent).toContain('Cobro registrado');
  });

  const DOS = { ...DOC, documentoId: 'doc-2', folio: 'A-000778' };
  async function montarDos() {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([DOC, DOS]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }
  async function perderYCerrar(m: M) {
    await abrirCobro(m);
    await enviar(m);
    const original = m.ctl.expectOne(`${POS}/cobros`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await asentar(m.f);
    for (const q of m.ctl.match(URL)) q.flush(pagina([DOC, DOS]));
    await asentar(m.f);
    return original;
  }
  const deshabilitado = (m: M, nombre: string) =>
    (boton(m.el, nombre) as HTMLButtonElement).disabled;
  const pulsarEn = async (m: M, selector: string) => {
    (m.el.querySelector(selector) as HTMLButtonElement).click();
    await asentar(m.f);
  };

  it('IT-243 H1, SPEC-POS-001 §5.1: con un cobro sin respuesta la página lo dice y no deja cobrar otro documento', async () => {
    const m = await montarDos();
    await perderYCerrar(m);
    expect(m.el.querySelector('[data-cobro-por-resolver]')?.textContent).toContain('A-000777');
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(deshabilitado(m, 'Cobrar A-000778')).toBe(true);
    expect(deshabilitado(m, 'Cobrar A-000777')).toBe(true);
    (m.f.componentInstance as unknown as { cobrar(d: unknown): void }).cobrar(DOS);
    await asentar(m.f);
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
  });

  it('IT-243 H1: consultado desde la página, dice el folio del documento enviado y libera los demás', async () => {
    const m = await montarDos();
    const original = await perderYCerrar(m);
    await pulsarEn(m, '[data-consultar]');
    const pagoId = original.request.body.pagos[0].pagoId;
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({ pagoId, documentoId: 'doc-1' });
    await asentar(m.f);
    for (const q of m.ctl.match(URL)) q.flush(pagina([DOS]));
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(m.el.querySelector('[data-cobro-resuelto]')?.textContent).toContain('A-000777');
    expect(m.el.querySelector('[data-cobro-por-resolver]')).toBeNull();
    expect(deshabilitado(m, 'Cobrar A-000778')).toBe(false);
  });

  it('IT-243 H1: «no quedó registrado» sin cancelar sigue a la vista; cancelado, el siguiente cobro sí sale', async () => {
    const m = await montarDos();
    await abrirCobro(m);
    await enviar(m);
    const original = m.ctl.expectOne(`${POS}/cobros`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    (capa().querySelector('[data-consultar]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${POS}/pagos/${original.request.body.pagos[0].pagoId}`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    m.ctl
      .expectOne((r) => r.url === `${POS}/cobros` && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(m.f);
    (capa().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await asentar(m.f);
    for (const q of m.ctl.match(URL)) q.flush(pagina([DOC, DOS]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-no-registrado]')).not.toBeNull();
    expect(deshabilitado(m, 'Cobrar A-000778')).toBe(true);
    await pulsarEn(m, '[data-cancelar-envio]');
    for (const q of m.ctl.match(URL)) q.flush(pagina([DOC, DOS]));
    await asentar(m.f);
    boton(m.el, 'Cobrar A-000778')?.click();
    await asentar(m.f);
    for (const q of m.ctl.match((x) => x.url === FORMAS_URL))
      q.flush(pagina([FORMA_EFECTIVO], 200));
    await asentar(m.f);
    await enviar(m);
    expect(m.ctl.expectOne(`${POS}/cobros`).request.body.documentoId).toBe('doc-2');
  });

  it('IT-243 H2, SPEC-POS-001 §5.1: solo la primera impresión es original; la siguiente va como copia', async () => {
    const m = await montar();
    await abrirCobro(m);
    await enviar(m);
    m.ctl.expectOne(`${POS}/cobros`).flush({
      documentoTipo: 'ven.documento',
      documentoId: 'doc-1',
      folio: 'A-000777',
      aplicado: 500,
      cambio: 0,
      saldoPorPagar: 0,
      pagado: true,
      pagos: [],
      turnoId: 't-1',
    });
    await asentar(m.f);
    const copias: string[] = [];
    for (let i = 0; i < 2; i++) {
      (capa().querySelector('[data-imprimir]') as HTMLButtonElement).click();
      await asentar(m.f);
      const q = m.ctl.expectOne((r) => r.url.includes('/comprobantes/doc-1'));
      copias.push(
        new globalThis.URL(q.request.urlWithParams, 'http://x').searchParams.get('copia') ?? '',
      );
      q.flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
      await asentar(m.f);
      const abiertos = document.querySelectorAll('app-comprobante [data-cerrar]');
      (abiertos[abiertos.length - 1] as HTMLButtonElement).click();
      await asentar(m.f);
    }
    expect(copias).toEqual(['false', 'true']);
    m.ctl.match(() => true);
  });

  it('IT-243 H7, diseño §8: sin servidor de sucursal no se abre ni se envía un cobro; al volver, sí', async () => {
    const m = await montar();
    await abrirCobro(m);
    await servidor(m, false);
    expect(capa().querySelector('[data-sin-servidor]')).not.toBeNull();
    expect((capa().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
    await enviar(m);
    m.ctl.expectNone(`${POS}/cobros`);
    (capa().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await asentar(m.f);
    for (const q of m.ctl.match(URL)) q.flush(pagina([DOC]));
    await asentar(m.f);
    expect((boton(m.el, 'Cobrar A-000777') as HTMLButtonElement).disabled).toBe(true);
    (m.f.componentInstance as unknown as { cobrar(d: unknown): void }).cobrar(DOC);
    await asentar(m.f);
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
    await servidor(m, true);
    expect((boton(m.el, 'Cobrar A-000777') as HTMLButtonElement).disabled).toBe(false);
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('axe con un cobro sin resolver a la vista', async () => {
    const m = await montarDos();
    await perderYCerrar(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());

/** Termina la sesión de quien estaba (como lo ve la pantalla, aunque siga viva). */
async function saleLaSesion() {
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  TestBed.tick();
  await new Promise((r) => setTimeout(r));
}

async function entraBeto(ctl: HttpTestingController, p: string[]) {
  const alta = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
  await alta;
  responderPermisos(ctl, permisos(...p));
  await new Promise((r) => setTimeout(r));
}

describe('Pendientes al cambiar la sesión (IT-185; SPEC-POS-001)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    restaurar = simularMedidasDeTabla();
    localStorage.clear();
  });
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
    restaurar();
    localStorage.clear();
  });

  const diario = () =>
    JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
      usuarioId: string;
      latido?: number;
    }[];
  const interno = (m: M) =>
    (m.f.componentInstance as unknown as { controlador: ControladorDeCobro }).controlador;

  async function cobroSinRespuesta(m: M) {
    await abrirCobro(m);
    await enviar(m);
    m.ctl.expectOne(`${POS}/cobros`).error(new ProgressEvent('error'));
    await asentar(m.f);
  }

  it('SPEC-POS-001, IT-185: la persona siguiente no ve ni reintenta el cobro sin respuesta', async () => {
    const m = await montar();
    await cobroSinRespuesta(m);
    expect(interno(m).fase()).toBe('por-confirmar');
    await saleLaSesion();
    await entraBeto(m.ctl, ['pos.cobro.registrar']);
    await asentar(m.f);
    expect(interno(m).fase()).toBe('captura');
    void interno(m).reintentar();
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(diario().map((e) => e.usuarioId)).toEqual(['ana']);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-185: al destruirse la pantalla no queda latido', async () => {
    const m = await montar();
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    await cobroSinRespuesta(m);
    m.f.destroy();
    const latido = diario()[0]?.latido;
    await vi.advanceTimersByTimeAsync(60_000);
    expect(diario()[0]?.latido).toBe(latido);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-185: un diálogo de cobro que quedó abierto no envía en la sesión siguiente', async () => {
    const m = await montar();
    await abrirCobro(m);
    await saleLaSesion();
    await entraBeto(m.ctl, ['pos.cobro.registrar']);
    await asentar(m.f);
    for (const q of m.ctl.match((r) => r.url === FORMAS_URL))
      q.flush(pagina([FORMA_EFECTIVO], 200));
    await asentar(m.f);
    await enviar(m);
    m.ctl.expectNone(`${POS}/cobros`);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-185: si la sesión cambia mientras se buscan anticipos, no se abre el cobro', async () => {
    const ctl = configurarVen([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('pos.cobro.registrar', 'ven.anticipo.recibir'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([DOC]));
    await asentar(f);
    boton(f.nativeElement, 'Cobrar A-000777')?.click();
    await asentar(f);
    const busqueda = ctl.expectOne((r) => r.url.endsWith('/ven/anticipos'));
    await saleLaSesion();
    busqueda.flush(pagina([]));
    await asentar(f);
    expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
    ctl.match(() => true);
  });

  const ORIGEN = { tipo: 'tal.orden', id: 'os-1' };
  const ANTICIPO_CON_SALDO = { id: 'an-1', folio: 'AN-000001', importe: 100, saldo: 100 };

  for (const caso of ['los anticipos', 'el documento'] as const) {
    for (const motivo of ['cambia la sesión', 'se destruye la pantalla'] as const) {
      it(`SPEC-POS-001, IT-192: si ${motivo} mientras se leen ${caso}, no se abre el diálogo de anticipos`, async () => {
        const ctl = configurarVen([], { banderas: { venPos: true, anticipos: true } });
        await conSesion(ctl, permisos('pos.cobro.registrar', 'ven.anticipo.recibir'));
        const f = TestBed.createComponent(Pendientes);
        f.detectChanges();
        ctl.expectOne(URL).flush(pagina([DOC]));
        await asentar(f);
        boton(f.nativeElement, 'Cobrar A-000777')?.click();
        await asentar(f);
        const irse = async () => {
          if (motivo === 'cambia la sesión') await saleLaSesion();
          else f.destroy();
        };
        const busqueda = ctl.expectOne((r) => r.url.endsWith('/ven/anticipos'));
        if (caso === 'los anticipos') {
          await irse();
          busqueda.flush(pagina([ANTICIPO_CON_SALDO]));
        } else {
          busqueda.flush(pagina([{ ...ANTICIPO_CON_SALDO, origen: ORIGEN }]));
          await asentar(f);
          const lectura = ctl.expectOne((r) => r.url.endsWith('/ven/documentos/doc-1'));
          await irse();
          lectura.flush({ ...DOC, origen: ORIGEN });
        }
        await new Promise((r) => setTimeout(r, 30));
        expect(document.querySelector('app-aplicar-anticipo-dialogo')).toBeNull();
        expect(document.querySelector('app-cobro-dialogo')).toBeNull();
        ctl.expectNone((r) => r.url.endsWith('/ven/documentos/doc-1'));
        ctl.match(() => true);
      });
    }
  }
});

describe('Pendientes: insignia «Taller» (IT-569; SPEC-TAL-004 §6.1, T6)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function montarCon(origenTipo: string, taller = true) {
    const ctl = configurarVen([], { banderas: { venPos: true, taller } });
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(Pendientes);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([{ ...DOC, origenTipo }]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('el documento de una orden de taller lleva la insignia en la lista y en el cobro', async () => {
    const m = await montarCon('tal.orden');
    expect(m.el.querySelector('[data-insignia-taller]')?.textContent?.trim()).toBe('Taller');
    await abrirCobro(m);
    expect(capa().querySelector('[data-insignia-taller]')?.textContent?.trim()).toBe('Taller');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con la bandera taller apagada no cambia nada', async () => {
    const m = await montarCon('tal.orden', false);
    expect(m.el.textContent).toContain('A-000777');
    expect(m.el.querySelector('[data-insignia-taller]')).toBeNull();
    const cols = (
      m.f.componentInstance as unknown as { columnas(): { clave: string; peso?: number }[] }
    ).columnas();
    expect(cols.find((c) => c.clave === 'folio')?.peso).toBeUndefined();
    await abrirCobro(m);
    expect(capa().querySelector('[data-insignia-taller]')).toBeNull();
  });

  it('el de mostrador no la lleva', async () => {
    const m = await montarCon('ven.documento');
    expect(m.el.querySelector('[data-insignia-taller]')).toBeNull();
    await abrirCobro(m);
    expect(capa().querySelector('[data-insignia-taller]')).toBeNull();
  });
});
