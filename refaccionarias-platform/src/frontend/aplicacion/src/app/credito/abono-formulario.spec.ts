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
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { PRESENTADOR_REAL } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, FORMA_EFECTIVO, POS, configurarVen } from '../../pruebas/ven';
import { ImpresionServicio } from '../ventas/impresion';
import {
  AVISO_AUTORIZACION_DEL_DESCUENTO,
  AVISO_DESCUENTO_SIN_AUTORIZAR,
  AVISO_SIGUE_ABIERTA,
  AbonoFormulario,
  calcularLiquidacion,
} from './abono-formulario';
import {
  ABONO,
  ABONO_CON_DESCUENTO,
  ABONO_UNO_SIN_DINERO,
  DOCS_UNO_SIN_DINERO,
  DOC_1,
  DOC_2,
  DOC_SI,
  FIN,
} from './datos-de-prueba';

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
    expect(texto).toContain('Si esa pestaña sigue abierta, resuélvalo allá');
    expect(texto).toContain('Si usted ya la cerró');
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

describe('Liquidar con descuento (IT-1246; SPEC-FIN-001 §15, DEC-339)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
    document.querySelectorAll('app-abono-formulario').forEach((x) => x.remove());
  });

  const R428 = { status: 428, statusText: 'Precondition Required' };
  const SOLICITUD = {
    tipo: 'requiere-autorizacion',
    solicitudId: 'sol-1',
    accion: 'fin.abono.autorizar_descuento',
    motivoRequerido: true,
    valorSolicitado: 100,
    unidad: 'importe',
    limiteUsuario: 0,
    descripcion: 'Descuento por liquidación del adeudo',
  };
  const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
  /** Tres saldos de 0.10, del más antiguo al más reciente (§15.3, cuarto caso). */
  const TRES_DE_DIEZ = ['01', '02', '03'].map((dia, i) => ({
    ...DOC_1,
    id: `dc-${i + 1}`,
    folio: `A-00020${i + 1}`,
    importe: 0.1,
    saldo: 0.1,
    vence: `2026-11-${dia}`,
  }));

  async function conDocumentos(docs: object[] = [DOC_1, DOC_2], con428 = false) {
    const ctl = configurarVen([
      {
        provide: RefSuperposicion,
        useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
      },
      ...(con428 ? [PRESENTADOR_REAL] : []),
    ]);
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(AbonoFormulario);
    const el = f.nativeElement as HTMLElement;
    document.body.appendChild(el);
    const m = { ctl, f, c: f.componentInstance as unknown as Interno, el };
    await asentar(f);
    m.c.clienteId.set('t-1');
    await asentar(f);
    ctl.expectOne((r) => r.url === `${FIN}/por-cobrar`).flush(pagina(docs, 200));
    await asentar(f);
    return m;
  }
  type D = Awaited<ReturnType<typeof conDocumentos>>;
  const en = (m: D, s: string) => m.el.querySelector<HTMLElement>(s);
  const texto = (m: D, s: string) => (en(m, s)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const cobrarBoton = (m: D) => en(m, '[data-cobrar]') as HTMLButtonElement;
  const campoValor = (m: D) =>
    campoPorEtiqueta(m.el, 'Monto del descuento') ?? campoPorEtiqueta(m.el, 'Porcentaje de');

  async function liquidar(m: D, tipo: 'Porcentaje' | 'Monto', valor: string) {
    if (!en(m, '[data-descuento]')) {
      (en(m, '[data-liquidar-con-descuento]') as HTMLInputElement).click();
      await asentar(m.f);
    }
    boton(en(m, '[data-descuento]')!, tipo)!.click();
    await asentar(m.f);
    escribir(campoValor(m), valor);
    await asentar(m.f);
  }
  async function elegirDocumentos(m: D, ...folios: string[]) {
    boton(m.el, 'Elegir documentos')!.click();
    await asentar(m.f);
    for (const folio of folios) {
      (en(m, `[aria-label="Liquidar el documento ${folio}"]`) as HTMLInputElement).click();
      await asentar(m.f);
    }
  }
  /** «Cobrar abono» y, en el diálogo de cobro, Enter: efectivo exacto por lo que dice el total. */
  async function cobrarExacto(m: D) {
    cobrarBoton(m).click();
    await asentar(m.f);
    formas(m.ctl);
    await asentar(m.f);
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
  }
  const resumen = (m: D) => [
    texto(m, '[data-saldo-total]'),
    texto(m, '[data-descuento-total]'),
    texto(m, '[data-a-cobrar]'),
  ];
  const repartos = (m: D) =>
    [...m.el.querySelectorAll('[data-reparto]')].map((x) => x.textContent?.trim());
  interface CuerpoConDescuento {
    documentoId: string;
    pagos: { importe: number; formaPagoId: string }[];
    abono: Record<string, unknown>;
    autorizacionId?: string;
  }
  /** El diálogo de autorización, encima del de cobro. */
  async function dialogoDeAutorizacion(): Promise<HTMLElement> {
    const buscar = () =>
      [...document.querySelectorAll<HTMLElement>('.ui-dialogo')].find((d) =>
        (d.textContent ?? '').includes('Acceso del autorizador'),
      );
    for (let i = 0; i < 1000 && !buscar(); i++) await esperarMs(5);
    await esperarMs(30);
    return buscar()!;
  }

  it('sin documentos abiertos no se ofrece la opción', async () => {
    const m = await conDocumentos([]);
    expect(en(m, '[data-liquidar-con-descuento]')).toBeNull();
    m.ctl.match(() => true);
  });

  it('con cliente y documentos abiertos se ofrece, apagada', async () => {
    const n = await conDocumentos();
    expect(en(n, '[data-liquidar-con-descuento]')).not.toBeNull();
    expect(en(n, '[data-descuento]')).toBeNull();
    n.ctl.match(() => true);
  });

  it('aceptación 1: saldos 500.00 y 300.00, «Monto» 100.00: resumen 800.00 / 100.00 / 700.00, reparto 62.50 y 37.50, y el cuerpo lleva el descuento y pagos por 700.00', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100');
    expect(resumen(m)).toEqual(['$800.00', '$100.00', '$700.00']);
    expect(repartos(m)).toEqual(['$62.50', '$37.50']);
    expect(texto(m, '[data-aviso-autorizacion]')).toBe(AVISO_AUTORIZACION_DEL_DESCUENTO);
    // Con descuento no se captura un importe: se cobra «A cobrar».
    expect(campoPorEtiqueta(m.el, 'Importe del abono')).toBeNull();
    expect(cobrarBoton(m).disabled).toBe(false);
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    const b = q.request.body as CuerpoConDescuento;
    expect(b.abono).toEqual({
      terceroId: 't-1',
      excedente: 'cambio',
      descuento: { tipo: 'monto', valor: 100 },
    });
    expect(b.pagos.map((p) => p.importe)).toEqual([700]);
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('aceptación 1: con «Elegir documentos», cada aplicación lleva el saldo completo del documento', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100.00');
    await elegirDocumentos(m, 'A-000101', 'A-000102');
    expect(resumen(m)).toEqual(['$800.00', '$100.00', '$700.00']);
    expect(repartos(m)).toEqual(['$62.50', '$37.50']);
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    const b = q.request.body as CuerpoConDescuento;
    expect(b.abono['aplicaciones']).toEqual([
      { documentoPorCobrarId: 'dc-1', importe: 500 },
      { documentoPorCobrarId: 'dc-2', importe: 300 },
    ]);
    expect(b.abono['descuento']).toEqual({ tipo: 'monto', valor: 100 });
    expect(b.pagos.map((p) => p.importe)).toEqual([700]);
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('con «Elegir documentos» sin marcar ninguno no se cobra, y solo se liquida lo marcado', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100');
    await elegirDocumentos(m);
    expect(texto(m, '[data-error-incluidos]')).toContain('Marque los documentos');
    expect(cobrarBoton(m).disabled).toBe(true);
    (en(m, '[aria-label="Liquidar el documento A-000101"]') as HTMLInputElement).click();
    await asentar(m.f);
    expect(resumen(m)).toEqual(['$500.00', '$100.00', '$400.00']);
    expect(repartos(m)).toEqual(['$100.00', '']);
    m.ctl.match(() => true);
  });

  it('aceptación 2: «Porcentaje» 15 con tres saldos de 0.10: descuento 0.05 y «A cobrar» 0.25 (no 0.06 / 0.24); los centavos sobrantes al más antiguo', async () => {
    const m = await conDocumentos(TRES_DE_DIEZ);
    await liquidar(m, 'Porcentaje', '15');
    expect(resumen(m)).toEqual(['$0.30', '$0.05', '$0.25']);
    expect(repartos(m)).toEqual(['$0.03', '$0.01', '$0.01']);
    m.ctl.match(() => true);
  });

  for (const [caso, tipo, valor, docs, mensaje] of [
    ['porcentaje 100', 'Porcentaje', '100', [DOC_1, DOC_2], 'menor que 100'],
    ['porcentaje 0', 'Porcentaje', '0', [DOC_1, DOC_2], 'mayor que 0'],
    ['porcentaje 100.5', 'Porcentaje', '100.5', [DOC_1, DOC_2], 'menor que 100'],
    ['monto igual al saldo', 'Monto', '800', [DOC_1, DOC_2], 'menor que el saldo ($800.00)'],
    ['tres decimales', 'Monto', '1.005', [DOC_1, DOC_2], 'dos decimales'],
    ['con coma', 'Monto', '1,5', [DOC_1, DOC_2], 'punto decimal'],
    [
      'descuento que redondea a 0.00',
      'Porcentaje',
      '0.01',
      [{ ...DOC_1, saldo: 10 }],
      'queda en $0.00',
    ],
    [
      '«A cobrar» en 0.00',
      'Porcentaje',
      '99',
      [{ ...DOC_1, saldo: 0.01 }],
      'no queda nada por cobrar',
    ],
  ] as const)
    it(`aceptación 3: ${caso}: mensaje en el campo, «Cobrar» deshabilitado y no se envía nada`, async () => {
      const m = await conDocumentos([...docs]);
      await liquidar(m, tipo, valor);
      const campo = campoValor(m)!;
      expect(campo.getAttribute('aria-invalid')).toBe('true');
      expect(m.el.textContent).toContain(mensaje);
      expect(cobrarBoton(m).disabled).toBe(true);
      expect(texto(m, '[data-a-cobrar]')).toBe('—');
      // Ni con Enter ni llamando al cobro: el foco vuelve al campo con error.
      (en(m, 'form') as HTMLFormElement).requestSubmit();
      m.c.cobrar(new Event('submit'));
      await asentar(m.f);
      expect(document.querySelector('app-cobro-dialogo')).toBeNull();
      expect(document.activeElement).toBe(campo);
      m.ctl.expectNone((r) => r.method === 'POST');
      m.ctl.match(() => true);
    });

  it('aceptación 3: sin valor no se cobra, y al intentarlo se pide', async () => {
    const m = await conDocumentos();
    (en(m, '[data-liquidar-con-descuento]') as HTMLInputElement).click();
    await asentar(m.f);
    expect(cobrarBoton(m).disabled).toBe(true);
    m.c.cobrar(new Event('submit'));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Escriba el valor del descuento.');
    expect(document.activeElement).toBe(campoValor(m));
    m.ctl.expectNone((r) => r.method === 'POST');
    m.ctl.match(() => true);
  });

  it('aceptación 4 y punto 2: el 428 de `fin.abono.autorizar_descuento` abre el diálogo, que exige el motivo; se reenvía con la misma clave y `autorizacionId`', async () => {
    const m = await conDocumentos([DOC_1, DOC_2], true);
    await liquidar(m, 'Monto', '100');
    await cobrarExacto(m);
    const primera = m.ctl.expectOne(`${POS}/cobros`);
    const clave = primera.request.headers.get('Idempotency-Key');
    const original = primera.request.body as CuerpoConDescuento;
    primera.flush(SOLICITUD, R428);
    const d = await dialogoDeAutorizacion();
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-del-jefe');
    boton(d, 'Autorizar')!.click();
    await esperarMs(20);
    // El motivo lo exige el diálogo (`motivoRequerido: true`): sin él no se aprueba.
    expect(d.textContent).toContain('Escriba el motivo de la autorización.');
    m.ctl.expectNone(`${API}/core/autorizaciones/sol-1/aprobar`);
    escribir(campoPorEtiqueta(d, 'Motivo'), 'Liquidación pactada');
    boton(d, 'Autorizar')!.click();
    await esperarMs(20);
    const aprobar = m.ctl.expectOne(`${API}/core/autorizaciones/sol-1/aprobar`);
    expect((aprobar.request.body as { motivo: string }).motivo).toBe('Liquidación pactada');
    aprobar.flush({ id: 'sol-1', estado: 'aprobada' });
    await esperarMs(20);
    const reenvio = m.ctl.expectOne(`${POS}/cobros`);
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    const b = reenvio.request.body as CuerpoConDescuento;
    expect(b.autorizacionId).toBe('sol-1');
    expect({ ...b, autorizacionId: undefined }).toEqual({ ...original, autorizacionId: undefined });
    cortar(reenvio);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  for (const como of ['Cancelar', 'Escape'] as const)
    it(`aceptación 4: con «${como}» en la autorización no se envía y el formulario conserva los datos`, async () => {
      const m = await conDocumentos([DOC_1, DOC_2], true);
      await liquidar(m, 'Monto', '100');
      await cobrarExacto(m);
      const primera = m.ctl.expectOne(`${POS}/cobros`);
      primera.flush(SOLICITUD, R428);
      const d = await dialogoDeAutorizacion();
      if (como === 'Cancelar') (d.querySelector('[data-cancelar]') as HTMLButtonElement).click();
      else
        d.dispatchEvent(
          new KeyboardEvent('keydown', {
            key: 'Escape',
            keyCode: 27,
            bubbles: true,
            cancelable: true,
          }),
        );
      await esperarMs(30);
      await asentar(m.f);
      m.ctl.expectNone(`${POS}/cobros`);
      m.ctl.expectNone(`${API}/core/autorizaciones/sol-1/aprobar`);
      expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
      expect(texto(m, '[data-aviso]')).toBe(AVISO_DESCUENTO_SIN_AUTORIZAR);
      expect((en(m, '[data-liquidar-con-descuento]') as HTMLInputElement).checked).toBe(true);
      expect(campoValor(m)!.value).toBe('100');
      expect(resumen(m)).toEqual(['$800.00', '$100.00', '$700.00']);
      expect(cobrarBoton(m).disabled).toBe(false);
      m.ctl.match(() => true);
    });

  for (const como of ['Cancelar', 'Escape'] as const)
    it(`sin descuento, con «${como}» en la autorización no se muestra el aviso del descuento`, async () => {
      const m = await conDocumentos([DOC_1, DOC_2], true);
      escribir(campoPorEtiqueta(m.el, 'Importe del abono'), '100');
      await asentar(m.f);
      await cobrarExacto(m);
      const primera = m.ctl.expectOne(`${POS}/cobros`);
      expect((primera.request.body as CuerpoConDescuento).abono['descuento']).toBeUndefined();
      primera.flush(SOLICITUD, R428);
      const d = await dialogoDeAutorizacion();
      if (como === 'Cancelar') (d.querySelector('[data-cancelar]') as HTMLButtonElement).click();
      else
        d.dispatchEvent(
          new KeyboardEvent('keydown', {
            key: 'Escape',
            keyCode: 27,
            bubbles: true,
            cancelable: true,
          }),
        );
      await esperarMs(30);
      await asentar(m.f);
      m.ctl.expectNone(`${API}/core/autorizaciones/sol-1/aprobar`);
      expect(texto(m, '[data-aviso]')).not.toContain(AVISO_DESCUENTO_SIN_AUTORIZAR);
      expect(m.el.textContent ?? '').not.toContain('el descuento no quedó autorizado');
      // Como antes de IT-1246: el diálogo de cobro sigue abierto con su propio error.
      expect(capa().querySelector('app-cobro-dialogo')).not.toBeNull();
      m.ctl.match(() => true);
    });

  for (const como of ['Cancelar', 'Escape'] as const)
    it(`sin descuento, con «${como}» en la autorización cae en el manejo de siempre: el error del cobro, el diálogo sigue abierto y no se envía nada más`, async () => {
      const m = await conDocumentos([DOC_1, DOC_2], true);
      escribir(campoPorEtiqueta(m.el, 'Importe del abono'), '100');
      await asentar(m.f);
      await cobrarExacto(m);
      const primera = m.ctl.expectOne(`${POS}/cobros`);
      expect((primera.request.body as CuerpoConDescuento).abono['descuento']).toBeUndefined();
      primera.flush(SOLICITUD, R428);
      const d = await dialogoDeAutorizacion();
      if (como === 'Cancelar') (d.querySelector('[data-cancelar]') as HTMLButtonElement).click();
      else
        d.dispatchEvent(
          new KeyboardEvent('keydown', {
            key: 'Escape',
            keyCode: 27,
            bubbles: true,
            cancelable: true,
          }),
        );
      await esperarMs(30);
      await asentar(m.f);
      const dc = capa().querySelector('app-cobro-dialogo') as HTMLElement;
      expect(dc).not.toBeNull();
      expect((dc.querySelector('[data-error-cobro]')?.textContent ?? '').trim()).toBe(
        'Esta acción necesita la autorización de otra persona. La solicitud queda pendiente: cuando la autorice, vuelva a guardar con los mismos datos y la operación termina.',
      );
      expect(texto(m, '[data-aviso]')).toBe('');
      expect(m.el.textContent ?? '').not.toContain(
        'No se cobró nada: el descuento no quedó autorizado. Los datos siguen capturados; cuando tenga la autorización, vuelva a cobrar.',
      );
      const cobrar = dc.querySelector('[data-cobrar]') as HTMLButtonElement;
      const cancelar = dc.querySelector('[data-cancelar]') as HTMLButtonElement;
      expect([cobrar.textContent?.trim(), cobrar.disabled]).toEqual(['Cobrar', false]);
      expect([cancelar.textContent?.trim(), cancelar.disabled]).toEqual(['Cancelar', false]);
      expect((campoPorEtiqueta(dc, 'Efectivo') as HTMLInputElement).value).toBe('100.00');
      expect((campoPorEtiqueta(m.el, 'Importe del abono') as HTMLInputElement).value).toBe('100');
      // Nada más sale: ni la aprobación ni un reenvío del cobro, tampoco un momento después.
      await esperarMs(100);
      await asentar(m.f);
      m.ctl.expectNone(`${API}/core/autorizaciones/sol-1/aprobar`);
      m.ctl.expectNone(`${POS}/cobros`);
      m.ctl.verify();
    });

  it('aceptación 5: 422 `fin.abono.descuento_no_liquida` muestra los importes del servidor y recalcula; no se reenvía solo', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100');
    await cobrarExacto(m);
    m.ctl.expectOne(`${POS}/cobros`).flush(
      {
        codigo: 'fin.abono.descuento_no_liquida',
        mensaje: 'x',
        saldoTotal: 750,
        descuento: 100,
        aCobrar: 650,
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await asentar(m.f);
    // Se vuelven a leer los saldos: otra caja pudo haber abonado.
    m.ctl
      .expectOne((r) => r.url === `${FIN}/por-cobrar`)
      .flush(pagina([{ ...DOC_1, saldo: 450 }, DOC_2], 200));
    await asentar(m.f);
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    expect(resumen(m)).toEqual(['$750.00', '$100.00', '$650.00']);
    expect(en(m, '[data-del-servidor]')).not.toBeNull();
    expect(texto(m, '[data-aviso]')).toContain('Otra caja pudo haber abonado');
    m.ctl.expectNone(`${POS}/cobros`);
    // El siguiente cobro, si la persona lo pide, es por lo que dijo el servidor.
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    expect((q.request.body as CuerpoConDescuento).pagos.map((p) => p.importe)).toEqual([650]);
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('aceptación 6: con descuento no se ofrece dejar el excedente a favor; el cambio en efectivo sí', async () => {
    const m = await conDocumentos();
    expect(m.el.textContent).toContain('Saldo a favor');
    await liquidar(m, 'Monto', '100');
    expect(
      [...m.el.querySelectorAll('[role="radio"]')].map((x) => x.textContent?.trim()),
    ).not.toContain('Saldo a favor');
    expect(texto(m, '[data-sin-saldo-a-favor]')).toContain('se le da cambio');
    cobrarBoton(m).click();
    await asentar(m.f);
    formas(m.ctl);
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Efectivo'), '1000');
    await asentar(m.f);
    expect(capa().querySelector('[data-cambio]')?.textContent).toContain('$300.00');
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    const b = q.request.body as CuerpoConDescuento;
    expect(b.abono['excedente']).toBe('cambio');
    expect(b.pagos.map((p) => p.importe)).toEqual([1000]);
    cortar(q);
    await asentar(m.f);
    m.ctl.match(() => true);
  });

  it('aceptación 7: con la respuesta 201, el aviso dice «Cobrado 700.00» y «Descuento por liquidación 100.00»; la tabla, cada documento en 0.00', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100');
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    const id = (q.request.body as CuerpoConDescuento).documentoId;
    q.flush(
      {
        documentoTipo: 'fin.abono',
        documentoId: id,
        folio: 'AB-0007',
        aplicado: 700,
        cambio: 0,
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 700, cambio: 0 }],
        turnoId: 'tu-1',
        abono: {
          id,
          folio: 'AB-0007',
          terceroId: 't-1',
          terceroNombre: 'Cliente de prueba',
          importe: 700,
          aplicaciones: [
            {
              documentoPorCobrarId: 'dc-1',
              folio: 'A-000101',
              importe: 437.5,
              saldoDespues: 0,
              descuento: 62.5,
            },
            {
              documentoPorCobrarId: 'dc-2',
              folio: 'A-000102',
              importe: 262.5,
              saldoDespues: 0,
              descuento: 37.5,
            },
          ],
          saldoRestanteDelCliente: 0,
          descuento: {
            tipo: 'monto',
            valor: 100,
            importe: 100,
            saldoTotal: 800,
            autorizacionId: 'sol-1',
          },
        },
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    // El diálogo de cobro dice «Listo» (no «Nueva venta»); al cerrarlo se lee el abono registrado.
    const listo = capa().querySelector('[data-nueva-venta]') as HTMLButtonElement;
    expect(listo.textContent?.trim()).toBe('Listo');
    listo.click();
    await asentar(m.f);
    m.ctl.expectOne(`${FIN}/abonos/${id}`).flush({ ...ABONO_CON_DESCUENTO, id });
    await asentar(m.f);
    expect(texto(m, '[data-cobrado]')).toBe('Cobrado $700.00.');
    expect(texto(m, '[data-descontado]')).toBe('Descuento por liquidación $100.00.');
    const filas = [...m.el.querySelectorAll('[data-aplicacion]')].map((f) =>
      [...f.querySelectorAll('td')].map((c) => c.textContent?.trim()),
    );
    expect(filas).toEqual([
      ['A-000101', '$437.50', '$62.50', '$0.00'],
      ['A-000102', '$262.50', '$37.50', '$0.00'],
    ]);
    expect(await violacionesAxe(m.el)).toEqual([]);
    m.ctl.match(() => true);
  });

  it('revisión: un documento antiguo que el descuento cubre todo sale con Cobrado 0.00, su saldo como Descuento y Saldo final 0.00', async () => {
    // Números de `RepartirDescuento` de IT-1245; ver DOCS_UNO_SIN_DINERO.
    const m = await conDocumentos(DOCS_UNO_SIN_DINERO);
    await liquidar(m, 'Monto', '99');
    expect(resumen(m)).toEqual(['$100.03', '$99.00', '$1.03']);
    expect(repartos(m)).toEqual(['$0.03', '$49.49', '$49.48']);
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    const b = q.request.body as CuerpoConDescuento;
    expect(b.pagos.map((p) => p.importe)).toEqual([1.03]);
    q.flush(
      {
        documentoTipo: 'fin.abono',
        documentoId: b.documentoId,
        folio: 'AB-0031',
        aplicado: 1.03,
        cambio: 0,
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 1.03, cambio: 0 }],
        turnoId: 'tu-1',
        abono: {
          id: b.documentoId,
          folio: 'AB-0031',
          terceroId: 't-1',
          terceroNombre: 'Cliente de prueba',
          importe: 1.03,
          // La copia de POS lleva una por documento, también la de 0.00 de dinero.
          aplicaciones: [
            {
              documentoPorCobrarId: 'dc-31',
              folio: 'A-000301',
              importe: 0,
              saldoDespues: 0,
              descuento: 0.03,
            },
            {
              documentoPorCobrarId: 'dc-32',
              folio: 'A-000302',
              importe: 0.51,
              saldoDespues: 0,
              descuento: 49.49,
            },
            {
              documentoPorCobrarId: 'dc-33',
              folio: 'A-000303',
              importe: 0.52,
              saldoDespues: 0,
              descuento: 49.48,
            },
          ],
          saldoRestanteDelCliente: 0,
          descuento: {
            tipo: 'monto',
            valor: 99,
            importe: 99,
            saldoTotal: 100.03,
            autorizacionId: 'sol-1',
          },
        },
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    (capa().querySelector('[data-nueva-venta]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${FIN}/abonos/${b.documentoId}`)
      .flush({ ...ABONO_UNO_SIN_DINERO, id: b.documentoId });
    await asentar(m.f);
    expect(texto(m, '[data-cobrado]')).toBe('Cobrado $1.03.');
    expect(texto(m, '[data-descontado]')).toBe('Descuento por liquidación $99.00.');
    const filas = [...m.el.querySelectorAll('[data-aplicacion]')].map((f) =>
      [...f.querySelectorAll('td')].map((c) => c.textContent?.trim()),
    );
    expect(filas).toEqual([
      ['A-000301', '$0.00', '$0.03', '$0.00'],
      ['A-000302', '$0.51', '$49.49', '$0.00'],
      ['A-000303', '$0.52', '$49.48', '$0.00'],
    ]);
    m.ctl.match(() => true);
  });

  it('un abono sin descuento se muestra como antes: «Importe» y una fila por documento', async () => {
    const m = await conDocumentos();
    m.c.importeTexto.set('600');
    await asentar(m.f);
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    q.flush({ codigo: 'fin.abono.ya_registrado' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url.startsWith(`${FIN}/abonos/`)).flush(ABONO);
    await asentar(m.f);
    expect(texto(m, '[data-abono] ui-aviso')).toContain('Importe $600.00.');
    expect(en(m, '[data-descontado]')).toBeNull();
    expect(m.el.querySelectorAll('[data-aplicacion]')).toHaveLength(2);
    m.ctl.match(() => true);
  });

  it('aceptación 10: teclado: opción, tipo, valor y «Cobrar» en orden de Tab; Enter cobra; Escape cierra el cobro sin enviar', async () => {
    const m = await conDocumentos();
    const focalizables = () =>
      [
        ...m.el.querySelectorAll<HTMLElement>(
          'button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])',
        ),
      ].filter((x) => x.getAttribute('tabindex') !== '-1');
    const opcion = en(m, '[data-liquidar-con-descuento]') as HTMLInputElement;
    // Espacio sobre la casilla es su clic nativo.
    opcion.focus();
    opcion.click();
    await asentar(m.f);
    const radio = en(m, '[data-descuento] [role="radio"][tabindex="0"]') as HTMLElement;
    expect(radio.textContent?.trim()).toBe('Porcentaje');
    radio.focus();
    radio.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    await asentar(m.f);
    expect(campoPorEtiqueta(m.el, 'Monto del descuento')).not.toBeNull();
    escribir(campoValor(m), '100');
    await asentar(m.f);
    const orden = focalizables();
    const pos = [
      opcion,
      en(m, '[data-descuento] [role="radio"][tabindex="0"]'),
      campoValor(m),
      cobrarBoton(m),
    ].map((x) => orden.indexOf(x as HTMLElement));
    expect(pos.every((p) => p >= 0)).toBe(true);
    expect([...pos].sort((a, b) => a - b)).toEqual(pos);
    // Etiquetas accesibles: el tipo, el valor y «A cobrar» en una región viva.
    expect(en(m, '[data-descuento] ui-segmentado')?.getAttribute('aria-label')).toBe(
      'Tipo de descuento',
    );
    expect(en(m, '[data-a-cobrar]')?.getAttribute('aria-live')).toBe('polite');
    expect(await violacionesAxe(m.el)).toEqual([]);
    // Enter en el valor envía el formulario: abre el cobro.
    (en(m, 'form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    formas(m.ctl);
    await asentar(m.f);
    const dialogo = capa().querySelector('app-cobro-dialogo') as HTMLElement;
    expect(dialogo).not.toBeNull();
    (document.activeElement ?? dialogo).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await asentar(m.f);
    expect(capa().querySelector('app-cobro-dialogo')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST');
    m.ctl.match(() => true);
  });

  it('aceptación 11: con un abono del mismo cliente sin respuesta, la liquidación con descuento tampoco se envía', async () => {
    const m = await conDocumentos();
    await liquidar(m, 'Monto', '100');
    await cobrarExacto(m);
    const q = m.ctl.expectOne(`${POS}/cobros`);
    cortar(q);
    await asentar(m.f);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    m.f.destroy();
    // Otro formulario (otra pestaña o el panel abierto de nuevo) con el mismo cliente.
    const f = TestBed.createComponent(AbonoFormulario);
    const n = {
      ...m,
      f,
      c: f.componentInstance as unknown as Interno,
      el: f.nativeElement as HTMLElement,
    };
    document.body.appendChild(n.el);
    await asentar(f);
    n.c.clienteId.set('t-1');
    await asentar(f);
    n.ctl.expectOne((r) => r.url === `${FIN}/por-cobrar`).flush(pagina([DOC_1, DOC_2], 200));
    await asentar(f);
    await liquidar(n, 'Monto', '100');
    expect(texto(n, '[data-cliente-bloqueado]')).toContain('Este cliente tiene un abono');
    expect(cobrarBoton(n).disabled).toBe(true);
    (en(n, 'form') as HTMLFormElement).requestSubmit();
    n.c.cobrar(new Event('submit'));
    await asentar(n.f);
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
    n.ctl.expectNone((r) => r.method === 'POST' && r.body !== null);
    n.ctl.match(() => true);
  });
});

describe('Cálculo de la liquidación con descuento (IT-1246; SPEC-FIN-001 §15.2)', () => {
  it('el cálculo: mitad hacia arriba sobre el total, R-DL-6 como el servidor y en centavos enteros', () => {
    const docs = [
      { id: 'b', saldo: 100, vence: '2026-11-02', fechaDocumento: '2026-10-01' },
      { id: 'a', saldo: 100, vence: '2026-11-01', fechaDocumento: '2026-10-01' },
      { id: 'c', saldo: 100, vence: '2026-11-02', fechaDocumento: '2026-10-01' },
    ];
    const r = calcularLiquidacion(docs, 'monto', '100');
    expect(r.ok && [...r.reparto.entries()]).toEqual([
      ['a', 33.34],
      ['b', 33.33],
      ['c', 33.33],
    ]);
    const p = calcularLiquidacion(docs.slice(0, 2), 'porcentaje', '10');
    expect(p.ok && [p.descuento, p.aCobrar]).toEqual([20, 180]);
    // 0.1 + 0.2 en flotante no es 0.3: en centavos sí.
    const q = calcularLiquidacion(
      [
        { id: 'x', saldo: 0.1, vence: '2026-11-01', fechaDocumento: '' },
        { id: 'y', saldo: 0.2, vence: '2026-11-02', fechaDocumento: '' },
      ],
      'monto',
      '0.1',
    );
    expect(q.ok && [q.saldo, q.descuento, q.aCobrar]).toEqual([0.3, 0.1, 0.2]);
  });
});

describe('Formato del comprobante de abono (IT-1248 parte B; DEC-294, DEC-136)', () => {
  const CLAVE = 'plataforma.comprobante.formato';
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    localStorage.clear();
  });

  /** Literal de `GET /pos/comprobantes/{abonoId}` para un abono (`ComprobanteDto`), con texto que se debe escapar. */
  const DEL_SERVIDOR = {
    esCopia: false,
    formato: '80',
    empresa: { nombre: 'Empresa de prueba', identificadorFiscal: 'XXX010101XXX' },
    sucursal: { codigo: 'S1', nombre: 'Sucursal de prueba' },
    pagos: [
      { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 700, cambio: 100, referencia: null },
    ],
    saldoPorPagar: 0,
    cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
    caja: { clave: 'C1', nombre: 'Caja de prueba' },
    leyendas: [],
    abono: {
      id: 'ab-1',
      folio: 'AB-000007',
      creadoEn: '2026-12-02T10:15:00-06:00',
      terceroId: 't-1',
      terceroNombre: 'Refacciones <Norte> & Hijos',
      importe: 600,
      cambio: 100,
      aplicaciones: [
        { documentoPorCobrarId: 'd-1', folio: 'A-000010', importe: 600, saldoDespues: 150.5 },
      ],
      saldoRestanteDelCliente: 150.5,
    },
  };
  /** SPEC-FIN-001 §15.3: 500.00 y 300.00 liquidados con 100.00 de descuento; se cobran 700.00 con 800.00 en efectivo. */
  const CON_DESCUENTO = {
    ...DEL_SERVIDOR,
    pagos: [
      { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 800, cambio: 100, referencia: null },
    ],
    abono: {
      ...DEL_SERVIDOR.abono,
      importe: 700,
      aplicaciones: [
        {
          documentoPorCobrarId: 'd-1',
          folio: 'A-000010',
          importe: 437.5,
          saldoDespues: 0,
          descuento: 62.5,
        },
        {
          documentoPorCobrarId: 'd-2',
          folio: 'A-000011',
          importe: 262.5,
          saldoDespues: 0,
          descuento: 37.5,
        },
      ],
      saldoRestanteDelCliente: 0,
      descuento: { tipo: 'porcentaje', valor: 12.5, importe: 100, saldoTotal: 800 },
    },
  };

  /** El ticket de 80 mm de hoy, renglón por renglón (sin la fecha, que depende de la zona del equipo). */
  const TICKET_80 = [
    '               Empresa de prueba',
    '               Sucursal de prueba',
    '------------------------------------------------',
    '              COMPROBANTE DE ABONO',
    'Folio: AB-000007',
    'Cliente: Refacciones <Norte> & Hijos',
    'Atendió: Cajera de prueba',
    'Caja: Caja de prueba',
    '------------------------------------------------',
    'Abono a A-000010                         $600.00',
    '  Saldo del documento                    $150.50',
    'ABONO                                    $600.00',
    '------------------------------------------------',
    'Efectivo                                 $700.00',
    '  Cambio                                 $100.00',
    'Saldo del cliente                        $150.50',
  ];
  const INICIO_80 =
    '<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Comprobante</title><style>@page{size:80mm auto;margin:0}html,body{margin:0}body{width:80mm}pre{width:48ch;margin:0 auto;padding:2mm 0;font:2.4mm/1.3 monospace;white-space:pre-wrap;overflow-wrap:anywhere}</style></head><body><pre>';
  const FIN_80 = '</pre></body></html>';
  const desescapar = (t: string) =>
    t
      .replaceAll('&lt;', '<')
      .replaceAll('&gt;', '>')
      .replaceAll('&quot;', '"')
      .replaceAll('&amp;', '&');

  async function montarConAbono(conDescuento = false) {
    const ctl = configurarVen([
      {
        provide: RefSuperposicion,
        useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
      },
    ]);
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(AbonoFormulario);
    const interno = f.componentInstance as unknown as {
      registrados: { set(v: readonly unknown[]): void };
    };
    interno.registrados.set([conDescuento ? ABONO_CON_DESCUENTO : { ...ABONO, id: 'ab-1' }]);
    await asentar(f);
    const imprimir = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(true);
    const raiz = f.nativeElement as HTMLElement;
    const grupo = () => raiz.querySelector<HTMLElement>('[data-abono] ui-segmentado')!;
    const opcion = (etiqueta: string) =>
      [...grupo().querySelectorAll<HTMLButtonElement>('[role="radio"]')].find(
        (b) => b.textContent!.trim() === etiqueta,
      )!;
    const id = conDescuento ? ABONO_CON_DESCUENTO.id : 'ab-1';
    /** Pulsa «Imprimir», contesta el servidor y devuelve la petición y el HTML que se mandó a imprimir. */
    const imprimirCon = async (respuesta: object = conDescuento ? CON_DESCUENTO : DEL_SERVIDOR) => {
      imprimir.mockClear();
      raiz.querySelector<HTMLButtonElement>(`[data-imprimir-abono="${id}"]`)!.click();
      const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/${id}`);
      q.flush(respuesta);
      await asentar(f);
      return { q, html: imprimir.mock.calls.at(-1)?.[0] as string | undefined };
    };
    return { ctl, f, raiz, grupo, opcion, imprimir, imprimirCon };
  }

  it('AC-1, AC-3, AC-4: por omisión elige «Ticket 80 mm» y el HTML del ticket es idéntico al de hoy', async () => {
    const m = await montarConAbono();
    const etiquetas = [...m.grupo().querySelectorAll('[role="radio"]')].map((b) =>
      b.textContent!.trim(),
    );
    expect(m.grupo().getAttribute('aria-label')).toBe('Formato');
    expect(etiquetas).toEqual(['Ticket 80 mm', 'Tamaño Carta', '58 mm']);
    expect(m.opcion('Ticket 80 mm').getAttribute('aria-checked')).toBe('true');
    const { q, html } = await m.imprimirCon();
    expect(q.request.params.get('formato')).toBe('80');
    expect(q.request.params.get('copia')).toBe('false');
    expect(html!.startsWith(INICIO_80)).toBe(true);
    expect(html!.endsWith(FIN_80)).toBe(true);
    const texto = desescapar(html!.slice(INICIO_80.length, -FIN_80.length));
    expect(texto.split('\n').filter((l) => !l.startsWith('Fecha: '))).toEqual(TICKET_80);
    expect(texto.split('\n').filter((l) => l.startsWith('Fecha: '))).toHaveLength(1);
    expect(html).toContain('Refacciones &lt;Norte&gt; &amp; Hijos');
    m.ctl.match(() => true);
  });

  it('AC-1, AC-2, AC-4, AC-5: al elegir «Tamaño Carta» se guarda, al servidor se le pide 80 y se imprime la hoja carta', async () => {
    const m = await montarConAbono();
    m.opcion('Tamaño Carta').click();
    await asentar(m.f);
    expect(localStorage.getItem(CLAVE)).toBe('carta');
    expect(m.opcion('Tamaño Carta').getAttribute('aria-checked')).toBe('true');
    const { q, html } = await m.imprimirCon();
    expect(q.request.params.get('formato')).toBe('80');
    expect(html).toContain('@page{size:letter;margin:12mm}');
    expect(html).not.toContain('@page{size:80mm auto;margin:0}');
    expect(html).toContain('Comprobante de abono');
    for (const t of [
      'Empresa de prueba',
      'Sucursal de prueba',
      'AB-000007',
      'Refacciones &lt;Norte&gt; &amp; Hijos',
      'Aplicaciones del abono',
      'A-000010',
      '$600.00',
      'Saldo del cliente',
      '$150.50',
      'Efectivo',
    ])
      expect(html).toContain(t);
    expect(html).not.toContain('<Norte>');
    expect(html).not.toMatch(/[Cc]osto|[Mm]argen/);
    // La reimpresión es copia y lo dice en la hoja.
    const otra = await m.imprimirCon({ ...DEL_SERVIDOR, esCopia: true });
    expect(otra.q.request.params.get('copia')).toBe('true');
    expect(otra.html).toContain('*** COPIA ***');
    expect(otra.html).toContain('@page{size:letter;margin:12mm}');
    m.ctl.match(() => true);
  });

  it('AC-1, AC-2: con «58 mm» se pide y se imprime el ticket de 58; al volver a «Ticket 80 mm», el de 80', async () => {
    const m = await montarConAbono();
    m.opcion('58 mm').click();
    await asentar(m.f);
    expect(localStorage.getItem(CLAVE)).toBe('58');
    const de58 = await m.imprimirCon({ ...DEL_SERVIDOR, formato: '58' });
    expect(de58.q.request.params.get('formato')).toBe('58');
    expect(de58.html).toContain('@page{size:58mm auto;margin:0}');
    expect(de58.html).not.toContain('@page{size:letter;margin:12mm}');
    m.opcion('Ticket 80 mm').click();
    await asentar(m.f);
    expect(localStorage.getItem(CLAVE)).toBe('80');
    const de80 = await m.imprimirCon();
    expect(de80.q.request.params.get('formato')).toBe('80');
    expect(de80.html).toContain('@page{size:80mm auto;margin:0}');
    m.ctl.match(() => true);
  });

  it('AC-4: lee la preferencia guardada (la misma clave de ventas) al abrir e imprime en ese formato', async () => {
    localStorage.setItem(CLAVE, 'carta');
    const m = await montarConAbono();
    expect(m.opcion('Tamaño Carta').getAttribute('aria-checked')).toBe('true');
    const { q, html } = await m.imprimirCon();
    expect(q.request.params.get('formato')).toBe('80');
    expect(html).toContain('@page{size:letter;margin:12mm}');
    m.ctl.match(() => true);
  });

  it('AC-4: si el almacenamiento falla no se rompe y el formato elegido vale en esta vista', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('sin almacenamiento');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('sin almacenamiento');
    });
    const m = await montarConAbono();
    expect(m.opcion('Ticket 80 mm').getAttribute('aria-checked')).toBe('true');
    m.opcion('Tamaño Carta').click();
    await asentar(m.f);
    expect(m.opcion('Tamaño Carta').getAttribute('aria-checked')).toBe('true');
    const { html } = await m.imprimirCon();
    expect(html).toContain('@page{size:letter;margin:12mm}');
    m.ctl.match(() => true);
  });

  it('AC-5, IT-1246: la hoja carta de un abono con descuento lleva el renglón «Descuento por liquidación» aparte de lo cobrado', async () => {
    const m = await montarConAbono(true);
    m.opcion('Tamaño Carta').click();
    await asentar(m.f);
    const { html } = await m.imprimirCon();
    expect(html).toContain('@page{size:letter;margin:12mm}');
    expect(html).toMatch(/<td>ABONO<\/td><td class="num">\$700\.00<\/td>/);
    expect(html).toMatch(
      /<td>Descuento por liquidación \(12\.5 %\)<\/td><td class="num">\$100\.00<\/td>/,
    );
    expect(html).toContain('A-000011');
    // En el ticket también: el mismo abono en 80 mm.
    m.opcion('Ticket 80 mm').click();
    await asentar(m.f);
    const ticket = await m.imprimirCon();
    expect(ticket.html).toContain('@page{size:80mm auto;margin:0}');
    expect(ticket.html).toMatch(/Descuento por liquidación \(12\.5 %\) +\$100\.00/);
    m.ctl.match(() => true);
  });

  it('AC-8, AC-9: si la impresión falla se avisa en usted y el abono sigue registrado', async () => {
    const m = await montarConAbono();
    m.opcion('Tamaño Carta').click();
    await asentar(m.f);
    m.imprimir.mockReturnValue(false);
    await m.imprimirCon();
    const aviso = m.raiz.querySelector('[data-abono] [data-error-comprobante]');
    expect(aviso?.textContent?.trim()).toBe(
      'No se pudo imprimir el comprobante. El abono ya está registrado: vuelva a intentarlo.',
    );
    expect(m.raiz.querySelector('[data-abono] code')?.textContent).toBe(ABONO.folio);
    m.ctl.expectNone((r) => r.method !== 'GET');
    m.ctl.match(() => true);
  });

  it('AC-10: el selector y «Imprimir» se alcanzan y se activan con teclado; axe sin violaciones', async () => {
    const m = await montarConAbono();
    const elegida = m.opcion('Ticket 80 mm');
    expect(elegida.tabIndex).toBe(0);
    expect(m.opcion('Tamaño Carta').tabIndex).toBe(-1);
    elegida.focus();
    elegida.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    await asentar(m.f);
    expect(m.opcion('Tamaño Carta').getAttribute('aria-checked')).toBe('true');
    expect(localStorage.getItem(CLAVE)).toBe('carta');
    const imprimirBoton = m.raiz.querySelector<HTMLButtonElement>('[data-imprimir-abono="ab-1"]')!;
    expect(imprimirBoton.tagName).toBe('BUTTON');
    expect(imprimirBoton.disabled).toBe(false);
    expect(await violacionesAxe(m.raiz)).toEqual([]);
    m.ctl.match(() => true);
  });
});

describe('IT-1276: texto en usted', () => {
  it('la otra pestaña abierta se resuelve en usted', () => {
    expect(AVISO_SIGUE_ABIERTA).toBe(
      'Todavía no se puede consultar desde aquí: el navegador da por abierta la otra pestaña. Resuélvalo allá o vuelva a intentarlo en unos minutos.',
    );
  });
});
