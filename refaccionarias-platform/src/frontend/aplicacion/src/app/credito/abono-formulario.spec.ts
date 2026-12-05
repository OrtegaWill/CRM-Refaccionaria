import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { CandadosLike, Pestana } from '@nucleo/comun/pestana';
import { anotarCobro } from '@nucleo/pos';
import { RefSuperposicion, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  capa,
  conSesion,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, FORMA_EFECTIVO, POS, configurarVen } from '../../pruebas/ven';
import { ImpresionServicio } from '../ventas/impresion';
import { AbonoFormulario } from './abono-formulario';
import { ABONO, DOC_2, DOC_SI, FIN } from './datos-de-prueba';

const TODOS = ['fin.abono.registrar', 'pos.cobro.registrar'];
const DIARIO = 'pos.diario-de-cobros';
const cortar = (q: { error(e: ProgressEvent): void }) => q.error(new ProgressEvent('error'));

/** Termina la sesión de quien estaba (como lo ve la pantalla, aunque siga viva). */
async function saleLaSesion() {
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  TestBed.tick();
  await new Promise((r) => setTimeout(r));
}

async function entraBeto(ctl: HttpTestingController, p: string[]) {
  const alta = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-123');
  // Otra persona de verdad: el diario la reconoce por su identificador del servidor.
  ctl.expectOne(`${API}/core/sesiones`).flush({ ...respuestaDeInicio(2), usuarioId: 'u2' });
  await alta;
  responderPermisos(ctl, permisos(...p));
  await new Promise((r) => setTimeout(r));
}

interface Interno {
  clienteId: { (): string | null; set(v: string | null): void };
  importeTexto: { (): string; set(v: string): void };
  observaciones: { (): string; set(v: string): void };
  aviso: () => string | null;
  registrados: () => readonly unknown[];
  bloqueado: () => boolean;
  cobrar(e: Event): void;
}

async function montar() {
  const ctl = configurarVen([
    {
      provide: RefSuperposicion,
      useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
    },
  ]);
  await conSesion(ctl, permisos(...TODOS));
  const f = TestBed.createComponent(AbonoFormulario);
  const c = f.componentInstance as unknown as Interno;
  return { ctl, f, c };
}
type M = Awaited<ReturnType<typeof montar>>;

function formas(ctl: HttpTestingController) {
  for (const q of ctl.match((r) => r.url === FORMAS_URL)) q.flush(pagina([FORMA_EFECTIVO], 200));
}

async function abrirCobro(m: M, cliente: string, importe: string) {
  m.c.clienteId.set(cliente);
  m.c.importeTexto.set(importe);
  await asentar(m.f);
  m.c.cobrar(new Event('submit'));
  await asentar(m.f);
  formas(m.ctl);
  await asentar(m.f);
}
async function enviarCobro(m: M) {
  (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
  await asentar(m.f);
}
/** Lo que hace la aplicación al cambiar de persona: cierra lo que haya encima. */
async function cambiarDePersona(m: M, cerrarDialogos = true) {
  await saleLaSesion();
  if (cerrarDialogos) TestBed.inject(SuperposicionServicio).cerrarTodo();
  await entraBeto(m.ctl, TODOS);
  await asentar(m.f);
}
interface Cuerpo {
  documentoId: string;
  abono: unknown;
  pagos: { pagoId: string }[];
}

describe('Abono al cambiar la sesión (IT-185; SPEC-FIN-001 §5.1, SPEC-POS-001)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('SPEC-POS-001, IT-185: con un abono en el aire, la persona siguiente envía con otro abonoId y nada del anterior', async () => {
    const m = await montar();
    await asentar(m.f);
    m.c.observaciones.set('de ana');
    await abrirCobro(m, 't-1', '600');
    await enviarCobro(m);
    const q1 = m.ctl.expectOne(`${POS}/cobros`);
    cortar(q1);
    await asentar(m.f);
    await cambiarDePersona(m);
    expect(m.c.clienteId()).toBeNull();
    expect(m.c.observaciones()).toBe('');
    expect(m.c.aviso()).toBeNull();
    await abrirCobro(m, 't-2', '100');
    await enviarCobro(m);
    const q2 = m.ctl.expectOne(`${POS}/cobros`);
    const a = q1.request.body as Cuerpo;
    const b = q2.request.body as Cuerpo;
    expect(b.documentoId).not.toBe(a.documentoId);
    expect(b.abono).toEqual({ terceroId: 't-2' });
    expect(q2.request.headers.get('Idempotency-Key')).not.toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    // La entrada de quien envió primero sigue a su nombre.
    expect(localStorage.getItem(DIARIO)).toContain(a.documentoId);
    m.ctl.match(() => true);
  });

  function anotarEnDuda() {
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'abono',
      clave: 'clave-1',
      documentoId: 'ab-duda',
      pagoIds: ['pg-1'],
    });
  }

  for (const caso of ['apartado', 'consultándose'] as const) {
    it(`SPEC-POS-001, IT-185: un abono recuperado y ${caso} no deja su abonoId a la persona siguiente`, async () => {
      const m = await montar();
      anotarEnDuda();
      await asentar(m.f);
      const consulta = m.ctl.expectOne(`${POS}/pagos/pg-1`);
      if (caso === 'apartado') cortar(consulta);
      await asentar(m.f);
      await cambiarDePersona(m);
      if (caso === 'consultándose') cortar(consulta);
      await asentar(m.f);
      expect(m.c.aviso()).toBeNull();
      expect(m.c.bloqueado()).toBe(false);
      await abrirCobro(m, 't-2', '100');
      await enviarCobro(m);
      const b = m.ctl.expectOne(`${POS}/cobros`).request.body as Cuerpo;
      expect(b.documentoId).not.toBe('ab-duda');
      m.ctl.match(() => true);
    });
  }

  function anotarDos() {
    for (const n of ['1', '2'])
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'abono',
        clave: `clave-${n}`,
        documentoId: `ab-${n}`,
        pagoIds: [`pg-${n}`],
        ruta: 'cobro',
      });
  }
  /** La sonda de la clave (H8, DEC-214): POST sin cuerpo a la ruta del envío original. */
  const esSonda = (url: string) => (r: { url: string; method: string; body: unknown }) =>
    r.url === url && r.method === 'POST' && r.body === null;
  /** 404 en la consulta del pago y, con la ruta anotada, la sonda en `/pos/cobros` con la clave de la entrada: 400, «no». */
  async function noEsta(m: M, n: string) {
    m.ctl.expectOne(`${POS}/pagos/pg-${n}`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    const sonda = m.ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(`clave-${n}`);
    sonda.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
  }
  const enDiario = () => localStorage.getItem(DIARIO) ?? '';

  it('SPEC-POS-001, IT-192: con dos abonos en duda se consultan los dos y no se cobra mientras falte uno', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    await noEsta(m, '1');
    await asentar(m.f);
    cortar(m.ctl.expectOne(`${POS}/pagos/pg-2`));
    await asentar(m.f);
    expect(m.c.bloqueado()).toBe(true);
    expect(m.c.aviso()).toBe('Un abono anterior no quedó registrado. Falta confirmar otro.');
    expect(enDiario()).not.toContain('ab-1');
    expect(enDiario()).toContain('ab-2');
    m.ctl.match(() => true);
  });

  it('DEC-214 R5: un abono en duda con su ruta no se da por no registrado con el 404 solo: decide la sonda en /pos/cobros', async () => {
    const m = await montar();
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'abono',
      clave: 'clave-7',
      documentoId: 'ab-7',
      pagoIds: ['pg-7'],
      ruta: 'cobro',
    });
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-7`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    // Sin respuesta de la sonda, la entrada no se borra.
    const sonda = m.ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe('clave-7');
    expect(enDiario()).toContain('ab-7');
    sonda.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
    await asentar(m.f);
    expect(m.c.bloqueado()).toBe(false);
    expect(enDiario()).not.toContain('ab-7');
    m.ctl.match(() => true);
  });

  it('DEC-214 C4: un abono anotado antes, sin ruta, no se sondea y con el 404 sigue «desconocido»', async () => {
    const m = await montar();
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'abono',
      clave: 'clave-8',
      documentoId: 'ab-8',
      pagoIds: ['pg-8'],
    });
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-8`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(m.c.bloqueado()).toBe(true);
    expect(enDiario()).toContain('ab-8');
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-192: si el primero quedó registrado, el segundo también se consulta', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await asentar(m.f);
    await noEsta(m, '2');
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-1`).flush(ABONO);
    await asentar(m.f);
    expect(m.c.registrados()).toHaveLength(1);
    expect(enDiario()).not.toContain('ab-');
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-192: destruido a media consulta, el segundo abono ya no se consulta', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    const primera = m.ctl.expectOne(`${POS}/pagos/pg-1`);
    m.f.destroy();
    cortar(primera);
    await new Promise((r) => setTimeout(r, 30));
    m.ctl.expectNone(`${POS}/pagos/pg-2`);
    m.ctl.match(() => true);
  });

  const abonoDe = (n: string) => ({ ...ABONO, id: `ab-${n}`, folio: `AB-000${n}` });
  const mostrados = (m: M) =>
    [...(m.f.nativeElement as HTMLElement).querySelectorAll('[data-abono] code')].map(
      (x) => x.textContent,
    );
  const boton = (m: M, selector: string) =>
    (m.f.nativeElement as HTMLElement).querySelector(selector) as HTMLButtonElement | null;

  it('SPEC-FIN-001 §5.1, IT-230: con dos abonos recuperados como registrados se muestran los dos, cada uno con su comprobante', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-2`).flush({ pagoId: 'pg-2' });
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-1`).flush(abonoDe('1'));
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-2`).flush(abonoDe('2'));
    await asentar(m.f);
    expect(mostrados(m)).toEqual(['AB-0001', 'AB-0002']);
    for (const n of ['1', '2']) {
      boton(m, `[data-imprimir-abono="ab-${n}"]`)!.click();
      const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/ab-${n}`);
      expect(q.request.params.get('copia')).toBe('false');
      cortar(q);
      await asentar(m.f);
    }
    expect(await violacionesAxe(m.f.nativeElement as HTMLElement)).toEqual([]);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-230: con uno registrado y otro en duda se avisa lo pendiente, y al consultarlo se muestra también', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await asentar(m.f);
    cortar(m.ctl.expectOne(`${POS}/pagos/pg-2`));
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-1`).flush(abonoDe('1'));
    await asentar(m.f);
    expect(mostrados(m)).toEqual(['AB-0001']);
    expect((m.f.nativeElement as HTMLElement).textContent).toContain(
      'Un abono anterior sin confirmar',
    );
    boton(m, '[data-consultar-anterior]')!.click();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-2`).flush({ pagoId: 'pg-2' });
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-2`).flush(abonoDe('2'));
    await asentar(m.f);
    expect(mostrados(m)).toEqual(['AB-0001', 'AB-0002']);
    expect(boton(m, '[data-consultar-anterior]')).toBeNull();
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-230: si el pendiente resulta no registrado, se dice en la vista de lo registrado', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await asentar(m.f);
    cortar(m.ctl.expectOne(`${POS}/pagos/pg-2`));
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-1`).flush(abonoDe('1'));
    await asentar(m.f);
    boton(m, '[data-consultar-anterior]')!.click();
    await asentar(m.f);
    await noEsta(m, '2');
    await asentar(m.f);
    expect((m.f.nativeElement as HTMLElement).querySelector('[data-aviso]')?.textContent).toContain(
      'El abono anterior no quedó registrado',
    );
    expect(mostrados(m)).toEqual(['AB-0001']);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-230: si el primero no se puede leer, el segundo registrado se muestra', async () => {
    const m = await montar();
    anotarDos();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-2`).flush({ pagoId: 'pg-2' });
    await asentar(m.f);
    cortar(m.ctl.expectOne(`${FIN}/abonos/ab-1`));
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/ab-2`).flush(abonoDe('2'));
    await asentar(m.f);
    expect(mostrados(m)).toEqual(['AB-0002']);
    m.ctl.match(() => true);
  });

  for (const via of ['al recargar', 'al consultarlo'] as const)
    for (const lectura of ['responde', 'falla'] as const)
      it(`SPEC-POS-001, IT-230: mientras se lee el abono recuperado ${via} no se puede cobrar otro, y la lectura ${lectura}`, async () => {
        const m = await montar();
        const cerrar = vi.spyOn(TestBed.inject(RefSuperposicion), 'cerrar');
        anotarEnDuda();
        await asentar(m.f);
        const pago = m.ctl.expectOne(`${POS}/pagos/pg-1`);
        if (via === 'al recargar') pago.flush({ pagoId: 'pg-1' });
        else {
          cortar(pago);
          await asentar(m.f);
          boton(m, '[data-consultar-anterior]')!.click();
          await asentar(m.f);
          m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
        }
        await asentar(m.f);
        const leyendo = m.ctl.expectOne(`${FIN}/abonos/ab-duda`);
        expect(boton(m, '[data-cobrar]')!.disabled).toBe(true);
        expect(boton(m, '[data-leyendo]')).not.toBeNull();
        await abrirCobro(m, 't-2', '100');
        expect(capa()?.querySelector('app-cobro-dialogo') ?? null).toBeNull();
        if (lectura === 'responde') {
          leyendo.flush({ ...ABONO, id: 'ab-duda' });
          await asentar(m.f);
          expect(m.c.registrados()).toHaveLength(1);
          expect(cerrar).not.toHaveBeenCalled();
        } else {
          cortar(leyendo);
          await asentar(m.f);
          expect(cerrar).toHaveBeenCalledWith(true);
          expect(m.c.bloqueado()).toBe(true);
        }
        m.ctl.expectNone(`${POS}/cobros`);
        m.ctl.match(() => true);
      });

  for (const motivo of ['cambia la sesión', 'se destruye el panel'] as const) {
    it(`SPEC-POS-001, IT-192: si ${motivo} mientras se lee el comprobante, no se imprime ni se anuncia`, async () => {
      const m = await montar();
      await asentar(m.f);
      const imprimir = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir');
      const c = m.f.componentInstance as unknown as {
        imprimirComprobante(id: string): Promise<void>;
        errorComprobante(): string | null;
      };
      const impresion = c.imprimirComprobante('ab-1');
      const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/ab-1`);
      if (motivo === 'cambia la sesión') await cambiarDePersona(m);
      else m.f.destroy();
      cortar(q);
      await impresion;
      expect(imprimir).not.toHaveBeenCalled();
      expect(c.errorComprobante()).toBeNull();
      m.ctl.match(() => true);
    });
  }

  it('SPEC-POS-001, IT-185: destruido antes de saber la pestaña, no consulta ni aparta lo pendiente', async () => {
    const m = await montar();
    anotarEnDuda();
    m.f.destroy();
    await new Promise((r) => setTimeout(r, 30));
    m.ctl.expectNone(`${POS}/pagos/pg-1`);
  });

  it('SPEC-POS-001, IT-185: un diálogo de cobro que quedó abierto no envía en la sesión siguiente', async () => {
    const m = await montar();
    await asentar(m.f);
    await abrirCobro(m, 't-1', '600');
    await cambiarDePersona(m, false);
    formas(m.ctl);
    await asentar(m.f);
    await enviarCobro(m);
    m.ctl.expectNone(`${POS}/cobros`);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-185: el abono que se estaba leyendo al cambiar la sesión no se enseña a la persona siguiente', async () => {
    const m = await montar();
    await asentar(m.f);
    await abrirCobro(m, 't-1', '600');
    await enviarCobro(m);
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush({ codigo: 'fin.abono.ya_registrado' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    const lectura = m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`));
    await cambiarDePersona(m);
    lectura.flush(ABONO);
    await asentar(m.f);
    expect(m.c.registrados()).toHaveLength(0);
    m.ctl.match(() => true);
  });
});

describe('Abono sobre un saldo inicial (IT-263; SPEC-FIN-001 §5.1 y §14.4)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  async function conDocumentos() {
    const m = await montar();
    await asentar(m.f);
    const interno = m.f.componentInstance as unknown as {
      modoElegido: { set(v: string): void };
    };
    m.c.clienteId.set('t-1');
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === `${FIN}/por-cobrar`)
      .flush(pagina([{ ...DOC_SI, saldo: 417.63 }, DOC_2], 200));
    await asentar(m.f);
    return { m, interno, el: m.f.nativeElement as HTMLElement };
  }

  it('lo lista con su marca y su saldo, sin enlace a ninguna venta; el documento de una venta no lleva marca', async () => {
    const { el } = await conDocumentos();
    const filas = [...el.querySelectorAll('[data-documento]')];
    expect(filas).toHaveLength(2);
    expect(filas[0].textContent).toContain('Saldo inicial · ANT-0001');
    expect(filas[0].textContent).toContain('$417.63');
    expect(filas[0].textContent).not.toContain('null');
    expect(filas[1].querySelector('[data-marca-saldo-inicial]')).toBeNull();
    expect(el.querySelector('[data-documentos] a')).toBeNull();
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('se le puede abonar eligiéndolo: viaja su identificador de documento por cobrar y nada de una venta', async () => {
    const { m, interno, el } = await conDocumentos();
    interno.modoElegido.set('elegir');
    await asentar(m.f);
    const entrada = el.querySelector<HTMLInputElement>('[data-aplicar]')!;
    entrada.value = '417.63';
    entrada.dispatchEvent(new Event('input'));
    m.c.importeTexto.set('417.63');
    await asentar(m.f);
    m.c.cobrar(new Event('submit'));
    await asentar(m.f);
    formas(m.ctl);
    await asentar(m.f);
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect((q.request.body as Cuerpo).abono).toEqual({
      terceroId: 't-1',
      aplicaciones: [{ documentoPorCobrarId: 'dc-9', importe: 417.63 }],
    });
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });
});

describe('Un solo abono sin respuesta por cliente en el navegador (IT-359; DEC-224, H-03 B; SPEC-FIN-001 §5.1)', () => {
  const NOTAS = 'fin.abonos-por-cliente';
  /** Lo que dicen los candados de la otra pestaña: `null` sin Web Locks, `true` abierta, `false` cerrada. */
  let otraViva: boolean | null;
  const MIA: Pestana = {
    dueno: () => 'mia',
    lista: Promise.resolve(),
    vivaDe: async () => otraViva,
  };
  const OTRA: Pestana = { dueno: () => 'otra', lista: Promise.resolve(), vivaDe: async () => true };
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    otraViva = null;
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    Reflect.deleteProperty(navigator, 'locks');
    limpiar();
    usarPestana(anterior);
    localStorage.clear();
  });

  /** Web Locks: el candado de la otra pestaña solo está libre si se cerró. */
  function conCandados(): void {
    const locks: CandadosLike = {
      request: async (nombre, _o, cuando) =>
        cuando(otraViva && nombre === 'pos-pestana-otra' ? null : { name: nombre }),
      query: async () => ({ held: [] }),
    };
    Object.defineProperty(navigator, 'locks', { configurable: true, value: locks });
  }

  interface Enviado {
    documentoId: string;
    pagoId: string;
    clave: string;
  }
  async function configurar() {
    const ctl = configurarVen([
      {
        provide: RefSuperposicion,
        useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
      },
    ]);
    await conSesion(ctl, permisos(...TODOS));
    return ctl;
  }
  async function abrirFormulario(ctl: HttpTestingController): Promise<M> {
    const f = TestBed.createComponent(AbonoFormulario);
    const m = { ctl, f, c: f.componentInstance as unknown as Interno };
    await asentar(f);
    return m;
  }
  /** Otra pestaña, con el mismo formulario, manda un abono del cliente y se queda sin respuesta. */
  async function enviadoEnOtraPestana(ctl: HttpTestingController, cliente: string) {
    usarPestana(OTRA);
    const a = await abrirFormulario(ctl);
    await abrirCobro(a, cliente, '12');
    await enviarCobro(a);
    const q = ctl.expectOne(`${POS}/cobros`);
    cortar(q);
    await asentar(a.f);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    a.f.destroy();
    usarPestana(MIA);
    const b = q.request.body as Cuerpo;
    const enviado: Enviado = {
      documentoId: b.documentoId,
      pagoId: b.pagos[0].pagoId,
      clave: q.request.headers.get('Idempotency-Key')!,
    };
    return enviado;
  }
  /** Una anotación sin cliente: de antes de esta regla, o cuya nota no se pudo escribir. */
  function sinNota(tipo: 'abono' | 'venta' = 'abono', usuarioId = 'ana') {
    usarPestana(OTRA);
    anotarCobro({
      usuarioId,
      tipo,
      clave: 'clave-otra',
      documentoId: 'ab-otra',
      pagoIds: ['pg-otra'],
      ruta: tipo === 'abono' ? 'cobro' : 'venta',
    });
    usarPestana(MIA);
  }
  const en = (m: M, s: string) => (m.f.nativeElement as HTMLElement).querySelector<HTMLElement>(s);
  const impedido = (m: M) => en(m, '[data-cliente-bloqueado]');
  const aviso = (m: M) => en(m, '[data-otra-pestana]');
  const botonCobrar = (m: M) => en(m, '[data-cobrar]') as HTMLButtonElement;
  const botonConsultar = (m: M) => en(m, '[data-consultar-pendiente]') as HTMLButtonElement;
  async function cambioEnElDiario(m: M) {
    window.dispatchEvent(new StorageEvent('storage', { key: DIARIO }));
    await asentar(m.f);
  }
  async function capturar(m: M, cliente: string) {
    m.c.clienteId.set(cliente);
    m.c.importeTexto.set('12');
    await asentar(m.f);
    m.ctl.match((r) => r.url === `${FIN}/por-cobrar`);
  }
  /** Enter en un campo: el envío del formulario. */
  async function enter(m: M) {
    (en(m, 'form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
  }
  const enDiario = () => localStorage.getItem(DIARIO) ?? '';
  const noEsta = { status: 404, statusText: 'Not Found' };
  const sonda400 = { status: 400, statusText: 'Bad Request' };

  it('H-03 B: con un abono del cliente sin respuesta en otra pestaña no sale otro, ni con Enter, y se dice cómo resolverlo', async () => {
    const ctl = await configurar();
    await enviadoEnOtraPestana(ctl, 'cliente-uno');
    const antes = enDiario();
    const m = await abrirFormulario(ctl);
    await capturar(m, 'cliente-uno');
    const texto = impedido(m)?.textContent ?? '';
    expect(texto).toContain('Este cliente tiene un abono del que todavía no se sabe');
    expect(texto).toContain('Si esa pestaña sigue abierta, resuélvelo allá');
    expect(texto).toContain('Si ya la cerraste');
    expect(botonCobrar(m).disabled).toBe(true);
    await enter(m);
    m.c.cobrar(new Event('submit'));
    await asentar(m.f);
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(enDiario()).toBe(antes);
    expect(await violacionesAxe(m.f.nativeElement as HTMLElement)).toEqual([]);
  });

  it('SPEC-FIN-001 §5.1 b: la nota no guarda el identificador del cliente', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    const notas = localStorage.getItem(NOTAS) ?? '';
    expect(notas).toContain(e.documentoId);
    expect(notas).not.toContain('cliente-uno');
    expect(enDiario()).not.toContain('cliente-uno');
  });

  it('H-03 B: un abono de otro cliente sí sale, con aviso y con otro documento y otra clave', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    const m = await abrirFormulario(ctl);
    await capturar(m, 'cliente-dos');
    expect(impedido(m)).toBeNull();
    expect(aviso(m)?.textContent).toContain('Hay un abono sin confirmar en otra pestaña');
    expect(botonCobrar(m).disabled).toBe(false);
    await abrirCobro(m, 'cliente-dos', '12');
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect((q.request.body as Cuerpo).documentoId).not.toBe(e.documentoId);
    expect(q.request.headers.get('Idempotency-Key')).not.toBe(e.clave);
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 b: sin saber de qué cliente es el abono sin respuesta, no sale ninguno', async () => {
    sinNota();
    const m = await abrirFormulario(await configurar());
    expect(impedido(m)?.textContent).toContain('no se sabe de qué cliente es');
    await capturar(m, 'cliente-dos');
    expect(botonCobrar(m).disabled).toBe(true);
    await enter(m);
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST');
    m.ctl.expectNone(`${POS}/pagos/pg-otra`);
  });

  it('H-03 B: si el otro abono sale con el cobro ya abierto, se comprueba antes de enviar y no sale', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    const [diario, notas] = [enDiario(), localStorage.getItem(NOTAS)!];
    localStorage.clear();
    const m = await abrirFormulario(ctl);
    await abrirCobro(m, 'cliente-uno', '12');
    // Sin evento `storage` de por medio: la comprobación es la de antes de enviar.
    localStorage.setItem(DIARIO, diario);
    localStorage.setItem(NOTAS, notas);
    await enviarCobro(m);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    expect(en(m, '[data-aviso]')?.textContent).toContain('No se cobró nada');
    expect(impedido(m)).not.toBeNull();
    const quedan = JSON.parse(enDiario()) as { documentoId: string }[];
    expect(quedan.map((x) => x.documentoId)).toEqual([e.documentoId]);
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 a: repetir el mismo envío se permite aunque aparezca otro abono sin respuesta', async () => {
    const m = await abrirFormulario(await configurar());
    await abrirCobro(m, 'cliente-uno', '12');
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    cortar(q);
    await asentar(m.f);
    sinNota();
    await cambioEnElDiario(m);
    // Con el envío propio sin resolver no se ofrece consultar el otro: lo pisaría.
    expect(impedido(m)).not.toBeNull();
    expect(botonConsultar(m)).toBeNull();
    capa().querySelector<HTMLButtonElement>('[data-reintentar]')!.click();
    await asentar(m.f);
    const otra = m.ctl.expectOne(`${POS}/cobros`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      q.request.headers.get('Idempotency-Key'),
    );
    expect(otra.request.body).toEqual(q.request.body);
    cortar(otra);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('H-03 B: con el formulario ya abierto aparece al anotarse allá, sigue aunque deje de latir y se quita al resolverse', async () => {
    const m = await abrirFormulario(await configurar());
    expect(impedido(m)).toBeNull();
    sinNota();
    await cambioEnElDiario(m);
    expect(impedido(m)).not.toBeNull();
    const [e] = JSON.parse(enDiario()) as Record<string, unknown>[];
    localStorage.setItem(DIARIO, JSON.stringify([{ ...e, latido: Date.now() - 200_000 }]));
    await cambioEnElDiario(m);
    expect(impedido(m)).not.toBeNull();
    localStorage.removeItem(DIARIO);
    await cambioEnElDiario(m);
    expect(impedido(m)).toBeNull();
    expect(botonCobrar(m).disabled).toBe(false);
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 d: pestaña dueña cerrada (Web Locks): al abrir se consulta, se sondea y queda libre', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    otraViva = false;
    conCandados();
    const m = await abrirFormulario(ctl);
    m.ctl.expectOne(`${POS}/pagos/${e.pagoId}`).flush({}, noEsta);
    await asentar(m.f);
    const sonda = m.ctl.expectOne((r) => r.method === 'POST' && r.url === `${POS}/cobros`);
    expect(sonda.request.body).toBeNull();
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(e.clave);
    sonda.flush({ codigo: 'core.peticion_mal_formada', mensaje: 'x' }, sonda400);
    await asentar(m.f);
    await capturar(m, 'cliente-uno');
    expect(impedido(m)).toBeNull();
    expect(botonCobrar(m).disabled).toBe(false);
    expect(enDiario()).not.toContain(e.documentoId);
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 d: la dueña se cierra con el formulario abierto: con el teclado se consulta, queda libre y el foco va a «Cobrar abono»', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    otraViva = true;
    conCandados();
    const m = await abrirFormulario(ctl);
    document.body.appendChild(m.f.nativeElement as HTMLElement);
    await capturar(m, 'cliente-uno');
    // Abierta: no se consulta ni se toma; se dice que se resuelve allá.
    botonConsultar(m).focus();
    expect(document.activeElement).toBe(botonConsultar(m));
    expect(botonConsultar(m).type).toBe('button');
    botonConsultar(m).click();
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/pagos/${e.pagoId}`);
    expect(en(m, '[data-sigue-abierta]')?.textContent).toContain('Todavía no se puede consultar');
    expect(botonCobrar(m).disabled).toBe(true);
    otraViva = false;
    botonConsultar(m).click();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${e.pagoId}`).flush({}, noEsta);
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url === `${POS}/cobros`)
      .flush({ codigo: 'core.peticion_mal_formada', mensaje: 'x' }, sonda400);
    await asentar(m.f);
    expect(impedido(m)).toBeNull();
    expect(botonCobrar(m).disabled).toBe(false);
    expect(document.activeElement).toBe(botonCobrar(m));
    (m.f.nativeElement as HTMLElement).remove();
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 d: sin Web Locks se puede consultar al vencer el latido; si quedó registrado se muestra', async () => {
    const ctl = await configurar();
    const e = await enviadoEnOtraPestana(ctl, 'cliente-uno');
    const m = await abrirFormulario(ctl);
    await capturar(m, 'cliente-uno');
    botonConsultar(m).click();
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/pagos/${e.pagoId}`);
    const [x] = JSON.parse(enDiario()) as Record<string, unknown>[];
    localStorage.setItem(DIARIO, JSON.stringify([{ ...x, latido: Date.now() - 200_000 }]));
    botonConsultar(m).click();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${e.pagoId}`).flush({ pagoId: e.pagoId });
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/${e.documentoId}`).flush({ ...ABONO, id: e.documentoId });
    await asentar(m.f);
    expect(en(m, '[data-abono-registrado]')).not.toBeNull();
    expect(enDiario()).not.toContain(e.documentoId);
    m.ctl.expectNone((r) => r.method === 'POST');
    m.ctl.match(() => true);
  });

  for (const [caso, anotar] of [
    ['una venta de otra pestaña', () => sinNota('venta')],
    ['el abono de otra persona', () => sinNota('abono', 'beto')],
  ] as const) {
    it(`SPEC-FIN-001 §5.1 e: ${caso} no avisa ni bloquea`, async () => {
      anotar();
      const m = await abrirFormulario(await configurar());
      await capturar(m, 'cliente-uno');
      expect(aviso(m)).toBeNull();
      expect(impedido(m)).toBeNull();
      expect(botonCobrar(m).disabled).toBe(false);
      m.ctl.match(() => true);
    });
  }

  it('H-03 B: si vuelve a entrar la misma persona, su abono en el aire sigue bloqueando y se puede consultar', async () => {
    const m = await abrirFormulario(await configurar());
    await abrirCobro(m, 'cliente-uno', '12');
    await enviarCobro(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    await saleLaSesion();
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    const alta = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
    await alta;
    responderPermisos(m.ctl, permisos(...TODOS));
    await asentar(m.f);
    await capturar(m, 'cliente-uno');
    await enter(m);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(impedido(m)).not.toBeNull();
    expect(botonConsultar(m)).not.toBeNull();
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('SPEC-FIN-001 §5.1 e: al cambiar de persona el bloqueo no pasa a la siguiente', async () => {
    sinNota();
    const m = await abrirFormulario(await configurar());
    expect(impedido(m)).not.toBeNull();
    await cambiarDePersona(m);
    expect(impedido(m)).toBeNull();
    await cambioEnElDiario(m);
    expect(impedido(m)).toBeNull();
    m.ctl.match(() => true);
  });
});
