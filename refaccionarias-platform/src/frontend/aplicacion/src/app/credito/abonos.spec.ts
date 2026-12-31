import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { anotarCobro } from '@nucleo/pos';
import { MENSAJES_FIN } from '@nucleo/finanzas';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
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
  MOTIVO_A,
  PRESENTADOR_REAL,
  elegirOpcion,
  solicitud428,
  terceroBuscado,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS, configurarVen, responderFormas } from '../../pruebas/ven';
import { ImpresionServicio } from '../ventas/impresion';
import { Abonos } from './abonos';
import { ABONO, ABONO_CON_DESCUENTO, CLIENTE, DOC_1, DOC_2, FIN } from './datos-de-prueba';
import { entradaDeReversa } from './reversa-abono';

/**
 * Lo mismo que `atender428` de `pruebas/inv`, con una espera de hasta 5 s para el diálogo: con el servidor cargado, el
 * primer `import()` del diálogo tarda más que los 0.5 s de ese auxiliar (que es compartido y no se toca desde aquí).
 */
async function atender428Lento(ctl: HttpTestingController, url: string, solicitud: object) {
  const primera = ctl.expectOne(url);
  const clave = primera.request.headers.get('Idempotency-Key');
  const cuerpoOriginal = primera.request.body;
  primera.flush(solicitud, { status: 428, statusText: 'Precondition Required' });
  for (let i = 0; i < 1000 && !document.querySelector('.ui-dialogo'); i++) await esperarMs(5);
  await esperarMs(30);
  const d = document.querySelector('.ui-dialogo') as HTMLElement;
  escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
  escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-del-jefe');
  boton(d, 'Autorizar')?.click();
  await esperarMs(20);
  ctl
    .expectOne(`${API}/core/autorizaciones/sol-1/aprobar`)
    .flush({ id: 'sol-1', estado: 'aprobada' });
  await esperarMs(20);
  return { clave, cuerpoOriginal, reenvio: ctl.expectOne(url) };
}

const LISTA = `${FIN}/abonos?pagina=1&tamano=50`;
const DOCS = `${FIN}/por-cobrar?pagina=1&tamano=200&terceroId=t-1&estado=abierto`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const TODOS = ['fin.abono.registrar', 'pos.cobro.registrar'];
const RESPUESTA_DE_COBRO = {
  documentoTipo: 'fin.abono',
  documentoId: 'x',
  folio: 'AB-0001',
  aplicado: 600,
  cambio: 0,
  pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 600, cambio: 0 }],
  turnoId: 't-1',
  abono: {
    id: 'x',
    folio: 'AB-0001',
    terceroId: 't-1',
    terceroNombre: 'Cliente de prueba',
    importe: 600,
    aplicaciones: [],
    saldoRestanteDelCliente: 200,
  },
};

async function montar(p = TODOS, con428 = false) {
  const ctl = configurarVen(con428 ? [PRESENTADOR_REAL] : [], {
    banderas: { venPos: true, core002: con428 },
  } as never);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Abonos);
  f.detectChanges();
  if (p.includes('fin.abono.registrar')) ctl.expectOne(LISTA).flush(pagina([ABONO]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}
type M = Awaited<ReturnType<typeof montar>>;

async function abrirAbono(m: M, docs: object[] = [DOC_1, DOC_2]) {
  (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
  await m.esperar();
  (await terceroBuscado(panel(), 'Cliente', m.esperar, m.ctl)).flush(pagina([CLIENTE], 20));
  await m.esperar();
  await elegirOpcion(m.esperar, panel(), 'Cliente', 'Cliente de prueba');
  m.ctl.expectOne(DOCS).flush(pagina(docs, 200));
  await m.esperar();
}

async function cobrar(m: M) {
  (panel().querySelector('[data-cobrar]') as HTMLButtonElement).click();
  await m.esperar();
  responderFormas(m.ctl);
  await m.esperar();
  (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
  await m.esperar();
}

const escapar = () =>
  (document.activeElement ?? document.body).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );

/** IT-109: una pestaña cuya primera marca no se pudo escribir. */
function pestanaRota() {
  const lista = Promise.reject(new Error('QuotaExceededError'));
  lista.catch(() => undefined);
  return usarPestana({ dueno: () => 'rota', lista, vivaDe: async () => null });
}

describe('Abonos (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003, AC-FIN-03)', () => {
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

  it('lista folio, cliente, importe y estado; revertir solo en los vigentes', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('AB-0001');
    expect(t).toContain('Cliente de prueba');
    expect(t).toContain('$600.00');
    expect(t).toContain('Vigente');
    expect(m.el.querySelector('[data-revertir]')).not.toBeNull();
    expect(m.el.querySelector('[data-en-duda]')).toBeNull();
  });

  it('IT-285: al volver a la lista avisa del abono y de la reversa de quien atiende que quedaron sin confirmar', async () => {
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'abono',
      clave: 'k-ab-9',
      documentoId: 'ab-9',
      pagoIds: ['pg-ab-9'],
      ruta: 'cobro',
    });
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'documento',
      clave: 'k-rev-9',
      documentoId: entradaDeReversa('ab-1', 'ana'),
      pagoIds: ['pg-rev-9'],
      ruta: 'reembolso',
    });
    // De otra persona: no se le enseña a quien atiende.
    anotarCobro({
      usuarioId: 'beto',
      tipo: 'abono',
      clave: 'k-ab-8',
      documentoId: 'ab-8',
      pagoIds: ['pg-ab-8'],
      ruta: 'cobro',
    });
    const m = await montar();
    expect(m.el.querySelector('[data-abono-en-duda]')).not.toBeNull();
    expect(m.el.querySelector('[data-reversa-en-duda]')).not.toBeNull();
    expect(m.el.querySelector('[data-en-duda]')?.textContent).toContain('Registrar abono');
  });

  describe('IT-290, C2: la reversa sin confirmar se resuelve desde el aviso (DEC-214; BR-FIN-003)', () => {
    /** El abono ya sale «Revertido» (sin botón «Revertir») y el diario aún tiene la reversa sin respuesta. */
    async function conReversaEnDuda() {
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'documento',
        clave: 'k-rev-290',
        documentoId: entradaDeReversa('ab-1', 'ana'),
        pagoIds: ['pg-rev-290'],
        ruta: 'reembolso',
      });
      const m = await montar();
      return m;
    }
    const consultar = async (m: M) => {
      (m.el.querySelector('[data-consultar-reversas]') as HTMLButtonElement).click();
      await m.esperar();
      return m.ctl.expectOne(`${POS}/pagos/pg-rev-290`);
    };
    const resultado = (m: M) =>
      m.el.querySelector('[data-resultado-reversa]')?.textContent?.trim() ?? '';
    const sonda = (m: M) =>
      m.ctl.expectOne((r) => r.url === `${POS}/reembolsos` && r.method === 'POST' && !r.body);
    const diario = () => localStorage.getItem('pos.diario-de-cobros') ?? '[]';

    it('si quedó registrada, lo dice, quita el aviso y vuelve a pedir la lista, sin salir de la pantalla', async () => {
      const m = await conReversaEnDuda();
      (await consultar(m)).flush({ pagoId: 'pg-rev-290', importe: -600 });
      await m.esperar();
      m.ctl.expectOne(LISTA).flush(pagina([{ ...ABONO, estado: 'revertido' }]));
      await m.esperar();
      expect(resultado(m)).toContain('sí quedó registrada');
      expect(m.el.querySelector('[data-reversa-en-duda]')).toBeNull();
      expect(diario()).toBe('[]');
      m.ctl.expectNone(`${POS}/reembolsos`);
    });

    it('con 404 y la sonda en /pos/reembolsos con su clave, «no quedó» quita el aviso', async () => {
      const m = await conReversaEnDuda();
      (await consultar(m)).flush({}, { status: 404, statusText: 'x' });
      await m.esperar();
      const s = sonda(m);
      expect(s.request.headers.get('Idempotency-Key')).toBe('k-rev-290');
      s.flush(
        { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
        { status: 400, statusText: 'Bad Request' },
      );
      await m.esperar();
      expect(resultado(m)).toContain('no quedó registrada');
      expect(m.el.querySelector('[data-reversa-en-duda]')).toBeNull();
      expect(diario()).toBe('[]');
    });

    it('sin respuesta definitiva (sin red; 404 con la sonda sin red) el aviso y la entrada siguen', async () => {
      const m = await conReversaEnDuda();
      (await consultar(m)).error(new ProgressEvent('error'));
      await m.esperar();
      expect(resultado(m)).toContain('Sigue sin saberse');
      expect(m.el.querySelector('[data-reversa-en-duda]')).not.toBeNull();
      expect(diario()).toContain('k-rev-290');
      (await consultar(m)).flush({}, { status: 404, statusText: 'x' });
      await m.esperar();
      sonda(m).error(new ProgressEvent('error'));
      await m.esperar();
      expect(m.el.querySelector('[data-reversa-en-duda]')).not.toBeNull();
      expect(diario()).toContain('k-rev-290');
    });

    it('la que tiene otra pestaña viva no se consulta ni se borra', async () => {
      const anterior = usarPestana({
        dueno: () => 'otra',
        lista: Promise.resolve(),
        vivaDe: async () => true,
      });
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'documento',
        clave: 'k-rev-290',
        documentoId: entradaDeReversa('ab-1', 'ana'),
        pagoIds: ['pg-rev-290'],
        ruta: 'reembolso',
      });
      usarPestana(anterior);
      const m = await montar();
      (m.el.querySelector('[data-consultar-reversas]') as HTMLButtonElement).click();
      await m.esperar();
      m.ctl.expectNone(`${POS}/pagos/pg-rev-290`);
      expect(resultado(m)).toContain('otra pestaña');
      expect(diario()).toContain('k-rev-290');
    });

    it('axe: el aviso con su botón', async () => {
      const m = await conReversaEnDuda();
      expect(await violacionesAxe(m.el)).toEqual([]);
    });
  });

  it('IT-283: la columna de acciones cabe Reimprimir y Revertir (peso 2), así «Revertir» recibe el clic a 1280 px', async () => {
    const m = await montar();
    const rejilla = m.el.querySelector('[style*="--plantilla"]') as HTMLElement | null;
    expect(rejilla?.style.getPropertyValue('--plantilla').trim()).toMatch(/2fr\)$/);
  });

  it('sin pos.cobro.registrar no se registra ni se revierte (el dinero entra por caja); sin fin.abono.registrar no se ve', async () => {
    const a = await montar(['fin.abono.registrar']);
    expect(a.el.querySelector('[data-nuevo]')).toBeNull();
    expect(a.el.querySelector('[data-revertir]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar(['pos.cobro.registrar']);
    expect(b.el.textContent).toContain('No tiene permiso para ver abonos');
  });

  it('AC-FIN-03: el abono entra por POST /pos/cobros con fin.abono, sin aplicaciones: por antigüedad, y nada va a /fin/abonos', async () => {
    const m = await montar();
    await abrirAbono(m);
    expect(panel().querySelectorAll('[data-documento]')).toHaveLength(2);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    await cobrar(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect(q.request.body).toEqual({
      documentoTipo: 'fin.abono',
      documentoId: expect.any(String),
      pagos: [{ pagoId: expect.any(String), formaPagoId: 'EFE', importe: 600 }],
      abono: { terceroId: 't-1' },
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(Object.keys(q.request.body as object)).not.toContain('sucursalId');
    q.flush({
      ...RESPUESTA_DE_COBRO,
      documentoId: (q.request.body as { documentoId: string }).documentoId,
    });
    await m.esperar();
    m.ctl.expectNone(`${FIN}/abonos`);
    // Cierra el diálogo de cobro: se lee el abono para mostrar cómo se aplicó, con lo que dice el servidor.
    boton(capa(), 'Listo')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`)).flush(ABONO);
    await m.esperar();
    const filas = panel().querySelectorAll('[data-aplicacion]');
    expect(filas).toHaveLength(2);
    expect(filas[1].textContent).toContain('$200.00');
  });

  for (const leido of [true, false]) {
    it(`IT-340 F2 (SPEC-FIN-001): abono ya registrado ${leido ? 'y leído' : 'aún leyéndose'}, Esc cierra sin preguntar y relee la lista`, async () => {
      const m = await montar();
      await abrirAbono(m);
      escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
      await cobrar(m);
      const q = m.ctl.expectOne(`${POS}/cobros`);
      q.flush({
        ...RESPUESTA_DE_COBRO,
        documentoId: (q.request.body as { documentoId: string }).documentoId,
      });
      await m.esperar();
      boton(capa(), 'Listo')?.click();
      await m.esperar();
      const lectura = m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`));
      if (leido) lectura.flush(ABONO);
      await m.esperar();
      escapar();
      await m.esperar();
      expect(document.body.textContent).not.toContain('Captura sin guardar');
      expect(panel()).toBeNull();
      m.ctl.expectOne(LISTA);
    });
  }

  it('AC-FIN-03: eligiendo documentos manda exactamente lo indicado, y el sobrante como saldo a favor', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Elegir documentos'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Saldo a favor'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    const entradas = panel().querySelectorAll('[data-aplicar]');
    escribir(entradas[0], '300');
    escribir(entradas[1], '300');
    await cobrar(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect((q.request.body as { abono: unknown }).abono).toEqual({
      terceroId: 't-1',
      aplicaciones: [
        { documentoPorCobrarId: 'dc-1', importe: 300 },
        { documentoPorCobrarId: 'dc-2', importe: 300 },
      ],
      excedente: 'saldoFavor',
    });
  });

  it('valida antes de cobrar: importe, «1,5», más que el saldo y más que el abono; no abre el cobro', async () => {
    const m = await montar();
    await abrirAbono(m);
    const cobrarSolo = async () => {
      (panel().querySelector('[data-cobrar]') as HTMLButtonElement).click();
      await m.esperar();
    };
    await cobrarSolo();
    expect(panel().textContent).toContain('Escriba el importe del abono');
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '1,5');
    await cobrarSolo();
    expect(panel().textContent).toContain('punto decimal');
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '100');
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Elegir documentos'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    const entradas = panel().querySelectorAll('[data-aplicar]');
    escribir(entradas[0], '501');
    await cobrarSolo();
    expect(panel().querySelector('[data-error-aplicar]')?.textContent).toContain(
      'no puede ser mayor que su saldo',
    );
    escribir(entradas[0], '200');
    await cobrarSolo();
    expect(panel().querySelector('[data-error-aplicar]')?.textContent).toContain(
      'mayor que el abono',
    );
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    m.ctl.expectNone(`${POS}/cobros`);
  });

  it('un cliente sin documentos abiertos lo dice: solo puede quedar como saldo a favor', async () => {
    const m = await montar();
    await abrirAbono(m, []);
    expect(panel().querySelector('[data-sin-adeudo]')).not.toBeNull();
  });

  it('criterio 4: otra caja abonó al mismo documento (excede_saldo): no se guardó nada, se relee y se dice el saldo actual', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '500');
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Elegir documentos'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-aplicar]')[0], '500');
    await cobrar(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush(
        { codigo: 'fin.abono.excede_saldo', documentoPorCobrarId: 'dc-1', saldo: 120 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    m.ctl.expectOne(DOCS).flush(pagina([{ ...DOC_1, saldo: 120 }], 200));
    await m.esperar();
    expect(panel().querySelector('[data-aviso]')?.textContent).toContain('$120.00');
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    expect(panel().querySelector('[data-documento]')?.textContent).toContain('$120.00');
  });

  it('un abono mayor que lo que debe, sin elegir qué hacer con el sobrante: dice cuánto sobra y no deja un envío congelado', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '1000');
    await cobrar(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush(
        { codigo: 'fin.abono.excede_adeudo', adeudo: 800, sobrante: 200 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    const t = panel().querySelector('[data-error-aplicar]')?.textContent ?? '';
    expect(t).toContain('$800.00');
    expect(t).toContain('$200.00');
    expect(t).toContain('saldo a favor');
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
  });

  it('criterio 2: respuesta perdida del cobro de un abono que sí se guardó: el mismo envío; el dinero no se cobra dos veces', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    await cobrar(m);
    const q1 = m.ctl.expectOne(`${POS}/cobros`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(capa(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${POS}/cobros`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.error(new ProgressEvent('error'));
    await m.esperar();
    // Consultar: el pago ya está registrado, así que no se cobra de nuevo.
    boton(capa(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    const pagoId = (q1.request.body as { pagos: { pagoId: string }[] }).pagos[0].pagoId;
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({
      pagoId,
      formaPagoId: 'EFE',
      importe: 600,
      cambio: 0,
      documentoTipo: 'fin.abono',
      documentoId: 'x',
    });
    await m.esperar();
    expect(capa().querySelector('[data-registrado]')).not.toBeNull();
    m.ctl.expectNone(`${POS}/cobros`);
  });

  it('un 409 fin.abono.ya_registrado es un éxito: no se cobra otra vez y se muestra el abono', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    await cobrar(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush({ codigo: 'fin.abono.ya_registrado' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`)).flush(ABONO);
    await m.esperar();
    expect(panel().querySelector('[data-abono-registrado]')).not.toBeNull();
  });

  it('DEC-145: el comprobante del abono sale de GET /pos/comprobantes/{abonoId}; la reimpresión va como copia y un fallo se dice', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    await cobrar(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush({ codigo: 'fin.abono.ya_registrado' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`)).flush(ABONO);
    await m.esperar();
    const impresion = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(true);
    (panel().querySelector('[data-imprimir-abono]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/${ABONO.id}`);
    expect(q.request.params.get('copia')).toBe('false');
    expect(q.request.params.get('formato')).toBe('80');
    q.flush({
      esCopia: false,
      formato: '80',
      empresa: { nombre: 'Empresa de prueba', identificadorFiscal: 'XXX010101XXX' },
      sucursal: { codigo: 'S1', nombre: 'Sucursal de prueba' },
      pagos: [
        { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 600, cambio: 0, referencia: null },
      ],
      saldoPorPagar: 0,
      cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
      caja: { clave: 'C1', nombre: 'Caja de prueba' },
      leyendas: [],
      abono: {
        id: ABONO.id,
        folio: 'AB-DEL-SERVIDOR',
        creadoEn: '2026-12-02T10:15:00-06:00',
        terceroId: 't-1',
        terceroNombre: 'Cliente de prueba',
        importe: 600,
        cambio: 0,
        aplicaciones: [
          { documentoPorCobrarId: 'd-1', folio: 'A-000001', importe: 600, saldoDespues: 0 },
        ],
        saldoRestanteDelCliente: 200,
      },
    });
    await m.esperar();
    expect(impresion.mock.calls[0][0]).toContain('AB-DEL-SERVIDOR');
    expect(impresion.mock.calls[0][0]).toContain('Cliente de prueba');
    // Segunda impresión: es copia y, si el servidor falla, se dice.
    (panel().querySelector('[data-imprimir-abono]') as HTMLButtonElement).click();
    await m.esperar();
    const q2 = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/${ABONO.id}`);
    expect(q2.request.params.get('copia')).toBe('true');
    q2.flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error-comprobante]')).not.toBeNull();
  });

  it('sin turno abierto el servidor lo dice en el cobro; nada queda registrado', async () => {
    const m = await montar();
    await abrirAbono(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
    await cobrar(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush({ codigo: 'BR-POS-001' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(capa().querySelector('[data-error-cobro]')?.textContent).toContain('turno abierto');
  });

  describe('IT-106: reimprimir desde la lista (FR-POS-005; SPEC-POS-001 §5.1)', () => {
    const boton106 = (m: M) => m.el.querySelector('[data-reimprimir]') as HTMLButtonElement | null;

    it('pide el comprobante como copia', async () => {
      const m = await montar();
      boton106(m)?.click();
      await esperarMs(50);
      await m.esperar();
      const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/${ABONO.id}`);
      expect(q.request.params.get('copia')).toBe('true');
      expect(q.request.params.get('formato')).toBe('80');
    });

    it('un 404 se dice tal cual, sin inventar la causa, y no hay nada que imprimir', async () => {
      const m = await montar();
      boton106(m)?.click();
      await esperarMs(50);
      await m.esperar();
      m.ctl
        .expectOne((r) => r.url === `${POS}/comprobantes/${ABONO.id}`)
        .flush({ detail: 'Texto del servidor' }, { status: 404, statusText: 'Not Found' });
      await m.esperar();
      expect(capa().querySelector('[data-error-comprobante]')).not.toBeNull();
      expect(capa().querySelector('[data-papel]')).toBeNull();
      expect((capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).disabled).toBe(
        true,
      );
      expect(capa().textContent).toContain('El abono sigue registrado');
      expect(capa().textContent).not.toMatch(/revertid|anulad|no existe el abono|venta/i);
    });

    it('si falla la impresión, habla del abono y no de una venta', async () => {
      const m = await montar();
      vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(false);
      boton106(m)?.click();
      await esperarMs(50);
      await m.esperar();
      m.ctl
        .expectOne((r) => r.url === `${POS}/comprobantes/${ABONO.id}`)
        .flush({
          esCopia: true,
          formato: '80',
          empresa: { nombre: 'Empresa de prueba', identificadorFiscal: 'XXX010101XXX' },
          sucursal: { codigo: 'S1', nombre: 'Sucursal de prueba' },
          pagos: [],
          saldoPorPagar: 0,
          cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
          caja: { clave: 'C1', nombre: 'Caja de prueba' },
          leyendas: [],
          abono: {
            id: ABONO.id,
            folio: 'AB-0001',
            creadoEn: '2026-12-02T10:15:00-06:00',
            terceroId: 't-1',
            terceroNombre: 'Cliente de prueba',
            importe: 600,
            cambio: 0,
            aplicaciones: [],
            saldoRestanteDelCliente: 200,
          },
        });
      await m.esperar();
      (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
      await m.esperar();
      const aviso = capa().querySelector('[data-falla-impresion]')?.textContent ?? '';
      expect(aviso).toContain('reimprima desde Abonos');
      expect(aviso).not.toMatch(/venta/i);
    });

    it('sin pos.cobro.registrar o con la caja apagada no hay botón', async () => {
      expect(boton106(await montar(['fin.abono.registrar']))).toBeNull();
      limpiar();
      TestBed.resetTestingModule();
      const ctl = configurarVen([], { banderas: { venPos: false } });
      await conSesion(ctl, permisos(...TODOS));
      const f = TestBed.createComponent(Abonos);
      f.detectChanges();
      ctl.expectOne(LISTA).flush(pagina([ABONO]));
      await asentar(f);
      expect((f.nativeElement as HTMLElement).querySelector('[data-reimprimir]')).toBeNull();
    });
  });

  describe('IT-049 punto 5: un abono sin confirmar tras recargar', () => {
    /** Respuesta perdida, y «recargar»: se cierra todo (el diario queda) y se abre el abono otra vez. */
    async function recargarConAbonoEnDuda() {
      const m = await montar();
      await abrirAbono(m);
      escribir(campoPorEtiqueta(panel(), 'Importe del abono'), '600');
      await cobrar(m);
      const q1 = m.ctl.expectOne(`${POS}/cobros`);
      q1.error(new ProgressEvent('error'));
      await m.esperar();
      boton(capa(), 'Cerrar')?.click();
      await m.esperar();
      (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
      await m.esperar();
      const confirmar =
        boton(capa(), 'Descartar') ?? boton(capa(), 'Salir') ?? boton(capa(), 'Cerrar');
      confirmar?.click();
      await m.esperar();
      (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
      await m.esperar();
      const cuerpo = q1.request.body as { documentoId: string; pagos: { pagoId: string }[] };
      return { m, cuerpo, pagoId: cuerpo.pagos[0].pagoId };
    }

    it('AC-FIN-03: al abrir consulta el pago del mismo abono; si sí quedó, lo muestra y no cobra otra vez', async () => {
      const { m, cuerpo, pagoId } = await recargarConAbonoEnDuda();
      m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({
        pagoId,
        formaPagoId: 'EFE',
        importe: 600,
        cambio: 0,
        documentoTipo: 'fin.abono',
        documentoId: cuerpo.documentoId,
      });
      await m.esperar();
      m.ctl.expectOne(`${FIN}/abonos/${cuerpo.documentoId}`).flush(ABONO);
      await m.esperar();
      expect(panel().querySelector('[data-abono-registrado]')).not.toBeNull();
      m.ctl.expectNone(`${POS}/cobros`);
      expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
    });

    it('sin red al consultar: «Cobrar abono» queda bloqueado, se explica y se libera al saber que no existe (404)', async () => {
      const { m, pagoId } = await recargarConAbonoEnDuda();
      m.ctl.expectOne(`${POS}/pagos/${pagoId}`).error(new ProgressEvent('error'));
      await m.esperar();
      expect(panel().querySelector('[data-sin-confirmar]')?.textContent).toContain(
        'solo se puede consultar',
      );
      expect((panel().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      boton(panel(), 'Consultar si ya se registró')?.click();
      await m.esperar();
      m.ctl.expectOne(`${POS}/pagos/${pagoId}`).error(new ProgressEvent('error'));
      await m.esperar();
      expect(panel().querySelector('[data-sigue-sin-saber]')).not.toBeNull();
      expect((panel().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      boton(panel(), 'Consultar si ya se registró')?.click();
      await m.esperar();
      m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({}, { status: 404, statusText: 'x' });
      await m.esperar();
      // H8 (DEC-214, R5): el abono se anotó con su ruta; el 404 solo no basta y decide la sonda en /pos/cobros.
      m.ctl
        .expectOne((r) => r.url === `${POS}/cobros` && r.method === 'POST' && r.body === null)
        .flush(
          { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
          { status: 400, statusText: 'Bad Request' },
        );
      await m.esperar();
      expect(panel().querySelector('[data-sin-confirmar]')).toBeNull();
      expect((panel().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(false);
      expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
    });
  });

  it('axe: la lista y el formulario de abono', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirAbono(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('Reversa de un abono (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003; SPEC-VEN-003 §5.1)', () => {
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

  const PAGOS = {
    pagos: [
      {
        pagoId: 'pg-1',
        formaPagoId: 'EFE',
        descripcion: 'Efectivo',
        importe: 400,
        cambio: 0,
        reembolsado: 0,
        reembolsable: 400,
        turnoId: 't-0',
        referencia: null,
      },
      {
        pagoId: 'pg-2',
        formaPagoId: 'TAR',
        descripcion: 'Tarjeta',
        importe: 200,
        cambio: 0,
        reembolsado: 0,
        reembolsable: 200,
        turnoId: 't-0',
        referencia: 'APR-1',
      },
    ],
    turnoActual: { abierto: true, deDiaAnterior: false },
  };

  async function abrirReversa(m: M, pagos: object = PAGOS, motivos: object[] = [MOTIVO_A]) {
    boton(m.el, 'Revertir el abono AB-0001')?.click();
    await m.esperar();
    const consulta = m.ctl.expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`);
    // Contrato con el servidor (IT-283, L4): el abono se consulta como `fin.abono`, por su identificador.
    expect(consulta.request.params.get('documentoTipo')).toBe('fin.abono');
    expect(consulta.request.params.get('documentoId')).toBe('ab-1');
    consulta.flush(pagos);
    const q = m.ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`);
    expect(q.request.params.get('tipo')).toBe('reversaAbono');
    q.flush(
      pagina(
        motivos.map((x) => ({ ...x, tipo: 'reversaAbono' })),
        200,
      ),
    );
    await m.esperar();
  }

  it('es total: un reembolso por pago, en su forma, hasta lo reembolsable que dice el servidor; con motivo y version', async () => {
    const m = await montar();
    await abrirReversa(m);
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    // El pago con tarjeta pide el folio de aprobación de la devolución.
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('folio de aprobación');
    m.ctl.expectNone(`${POS}/reembolsos`);
    escribir(campoPorEtiqueta(panel(), 'Folio de aprobación de la devolución'), 'DEV-9');
    await m.esperar();
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${POS}/reembolsos`);
    expect(q.request.body).toEqual({
      tipo: 'abono',
      abonoId: 'ab-1',
      operacionId: expect.any(String),
      motivoId: 'mo-1',
      reembolsos: [
        { pagoId: expect.any(String), compensaAPagoId: 'pg-1', formaPagoId: 'EFE', importe: 400 },
        {
          pagoId: expect.any(String),
          compensaAPagoId: 'pg-2',
          formaPagoId: 'TAR',
          importe: 200,
          referencia: 'DEV-9',
        },
      ],
      version: 7,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      tipo: 'abono',
      operacionId: 'x',
      importeAReembolsar: 600,
      reembolsos: [],
      turnoId: 't-1',
      resultado: {
        abonoId: 'ab-1',
        estado: 'revertido',
        importeRevertido: 600,
        documentosReabiertos: [{ documentoPorCobrarId: 'dc-1', saldo: 500 }],
      },
    });
    await m.esperar();
    expect(panel().querySelector('[data-revertido]')?.textContent).toContain('$500.00');
  });

  it('IT-340 F2 (BR-FIN-003): con la reversa registrada, Esc cierra sin preguntar y relee la lista', async () => {
    const m = await montar();
    await abrirReversa(m);
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    escribir(campoPorEtiqueta(panel(), 'Folio de aprobación de la devolución'), 'DEV-9');
    await m.esperar();
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(`${POS}/reembolsos`).flush({
      tipo: 'abono',
      resultado: { abonoId: 'ab-1', estado: 'revertido', documentosReabiertos: [] },
    });
    await m.esperar();
    expect(panel().querySelector('[data-revertido]')).not.toBeNull();
    escapar();
    await m.esperar();
    expect(document.body.textContent).not.toContain('Captura sin guardar');
    expect(panel()).toBeNull();
    m.ctl.expectOne(LISTA);
  });

  it('la reversa pide autorización (428) y reenvía con la misma clave', async () => {
    // Con la máquina cargada, el primer `import()` del diálogo tarda más que la espera del auxiliar: se precarga.
    await import('../autorizacion/presentador.carga');
    const m = await montar(TODOS, true);
    await abrirReversa(m, { ...PAGOS, pagos: [PAGOS.pagos[0]] });
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    const { clave, cuerpoOriginal, reenvio } = await atender428Lento(m.ctl, `${POS}/reembolsos`, {
      ...solicitud428('fin.abono.autorizar_reversa', 600, 'importe'),
      documentoTipo: 'fin.abono',
    });
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(reenvio.request.body).toEqual({
      ...(cuerpoOriginal as object),
      autorizacionId: 'sol-1',
    });
    // DEC-214 C3 (IT-285): el plazo va en cada petición, también en el reenvío; mientras se esperaba la autorización no se
    // consultó ni se sondeó nada (la sonda es un POST sin cuerpo).
    expect(reenvio.request.timeout).toBe(30_000);
    m.ctl.expectNone((r) => r.method === 'POST' && r.body === null);
    m.ctl.expectNone((r) => r.url.startsWith(`${POS}/pagos/`));
    // El envío termina: uno en el aire quedaría vivo en el módulo y otras pruebas no sondearían ese abono.
    reenvio.error(new ProgressEvent('error'));
    await m.esperar();
  });

  it('sin turno abierto lo dice; sin motivos configurados lo dice y no deja revertir', async () => {
    const m = await montar();
    await abrirReversa(m, { ...PAGOS, turnoActual: { abierto: false, deDiaAnterior: false } }, []);
    expect(panel().querySelector('[data-sin-turno]')).not.toBeNull();
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((panel().querySelector('[data-revertir]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('un saldo a favor ya usado impide la reversa y dice qué hacer', async () => {
    const m = await montar();
    await abrirReversa(m, { ...PAGOS, pagos: [PAGOS.pagos[0]] });
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${POS}/reembolsos`)
      .flush({ codigo: 'fin.abono.saldo_favor_usado' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Deshaga primero esa aplicación',
    );
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
  });

  it('un abono ya revertido (409) se toma como hecho; nunca se devuelve dos veces', async () => {
    const m = await montar();
    await abrirReversa(m, { ...PAGOS, pagos: [PAGOS.pagos[0]] });
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${POS}/reembolsos`)
      .flush({ codigo: 'fin.abono.ya_revertido' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-revertido]')).not.toBeNull();
  });

  it('respuesta perdida: el mismo envío con la misma clave; consultar por el pago negativo (200: el dinero ya se devolvió)', async () => {
    const m = await montar();
    await abrirReversa(m, { ...PAGOS, pagos: [PAGOS.pagos[0]] });
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${POS}/reembolsos`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect((panel().querySelector('[data-revertir]') as HTMLButtonElement).disabled).toBe(true);
    boton(panel(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${POS}/reembolsos`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    const pagoId = (q1.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({
      pagoId,
      formaPagoId: 'EFE',
      importe: -400,
      cambio: 0,
      documentoTipo: 'fin.abono',
      documentoId: 'ab-1',
    });
    await m.esperar();
    expect(panel().querySelector('[data-revertido]')).not.toBeNull();
    m.ctl.expectNone(`${POS}/reembolsos`);
  });

  it('axe: el panel de reversa', async () => {
    const m = await montar();
    await abrirReversa(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('Abono sin marca de pestaña (IT-109)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lo dice, no deja cobrar y se puede salir', async () => {
    const anterior = pestanaRota();
    try {
      const m = await montar();
      (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
      await m.esperar();
      expect(panel().querySelector('[data-aviso]')?.textContent).toContain('Libere espacio');
      expect((panel().querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
      await vi.waitFor(() => expect(document.querySelector('app-abono-formulario')).toBeNull());
      await m.esperar();
    } finally {
      usarPestana(anterior);
    }
  });
});

describe('Lista de abonos con descuento por liquidación (IT-1246; SPEC-FIN-001 §15.6)', () => {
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

  it('«Descontado» va aparte de «Importe», que es solo el dinero; sin descuento queda vacío', async () => {
    const ctl = configurarVen([], { banderas: { venPos: true } } as never);
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Abonos);
    f.detectChanges();
    ctl.expectOne(LISTA).flush(pagina([ABONO_CON_DESCUENTO, ABONO]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const encabezados = [...el.querySelectorAll('[role="columnheader"], th')].map((x) =>
      x.textContent?.trim(),
    );
    expect(encabezados).toContain('Descontado');
    const filas = [...el.querySelectorAll('[role="row"]')]
      .map((x) => (x.textContent ?? '').replace(/\s+/g, ' '))
      .filter((t) => t.includes('AB-000'));
    const conDescuento = filas.find((t) => t.includes('AB-0007'))!;
    expect(conDescuento).toContain('$700.00');
    expect(conDescuento).toContain('$100.00');
    expect(conDescuento).not.toContain('$800.00');
    const sinDescuento = filas.find((t) => t.includes('AB-0001'))!;
    expect(sinDescuento).toContain('$600.00');
    expect(sinDescuento).not.toContain('$100.00');
    expect(await violacionesAxe(el)).toEqual([]);
  });
});

describe('Textos de FIN en usted (IT-1288)', () => {
  it('los mensajes de crédito y abonos hablan de usted', () => {
    expect(MENSAJES_FIN['fin.credito.motivo_requerido']).toBe(
      'Para cancelar el crédito escriba el motivo.',
    );
    expect(MENSAJES_FIN['fin.abono.sin_adeudo']).toContain(
      'Para abonar elija que lo que sobre quede como saldo a favor.',
    );
  });
});
