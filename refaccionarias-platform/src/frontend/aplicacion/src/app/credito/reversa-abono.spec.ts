import type { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Abono } from '@nucleo/finanzas';
import { anotarCobro } from '@nucleo/pos';
import type { Pestana } from '@nucleo/comun/pestana';
import { AVISO_SIN_DIARIO } from '@nucleo/comun/operacion-con-diario';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import {
  API,
  asentar,
  configurar,
  conSesion,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { ABONO, ABONO_CON_DESCUENTO } from './datos-de-prueba';
import {
  AVISO_REVERSA_EN_OTRA_PESTANA,
  AVISO_REVERSA_NO_QUEDO,
  AVISO_REVERSA_SIN_RESOLVER,
  ReversaAbono,
  entradaDeReversa,
} from './reversa-abono';

const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };
const OTRA: Pestana = { dueno: () => 'otra', lista: Promise.resolve(), vivaDe: async () => true };
/** La reversa del abono `ab-1` de `ana`, a nombre de la pestaña en uso. */
const anotarEnOtraPestana = () =>
  anotarCobro({
    usuarioId: 'ana',
    tipo: 'documento',
    clave: 'k-otra',
    documentoId: entradaDeReversa('ab-1', 'ana'),
    pagoIds: ['pg-otra'],
    ruta: 'reembolso',
  });

describe('Reversa de abono sin espacio (SPEC-POS-001, DEC-196)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    vi.restoreAllMocks();
    usarPestana(anterior);
    limpiar();
  });

  it('CP-POS-56: sin poder escribir el diario no sale el dinero de la reversa', async () => {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    const escribirDeVerdad = Storage.prototype.setItem;
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
      if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      error: () => { mensaje: string } | null;
      revertir(e: Event): Promise<void>;
    };
    c.motivoId.set('mo-1');
    void c.revertir(new Event('submit'));
    await asentar(f);
    ctl.expectNone(`${POS}/reembolsos`);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_DIARIO);
  });
});

/** Termina la sesión de quien estaba (como lo ve la pantalla, aunque siga viva). */
async function saleLaSesion() {
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  TestBed.tick();
  await new Promise((r) => setTimeout(r));
}

async function entraBeto(ctl: HttpTestingController) {
  const alta = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
  await alta;
  responderPermisos(ctl, permisos('pos.cobro.registrar'));
  await new Promise((r) => setTimeout(r));
}

describe('Reversa de abono descartada (IT-185; SPEC-FIN-001 §5.1)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    vi.useRealTimers();
    usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });

  interface Interno {
    motivoId: { set(v: string): void };
    respuesta: unknown;
    revertir(e: Event): Promise<void>;
  }

  async function enviada() {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    const c = f.componentInstance as unknown as Interno;
    c.motivoId.set('mo-1');
    void c.revertir(new Event('submit'));
    await asentar(f);
    return { ctl, f, c, q: ctl.expectOne(`${POS}/reembolsos`) };
  }
  const latido = () =>
    (JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as { latido?: number }[])[0]
      ?.latido;

  it('SPEC-POS-001, IT-185: al destruirse con la respuesta perdida no queda latido', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    m.f.destroy();
    const antes = latido();
    expect(antes).toBeDefined();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(latido()).toBe(antes);
  });

  for (const caso of ['destruida', 'con otra sesión'] as const) {
    it(`SPEC-POS-001, IT-185: la respuesta que llega ${caso} no se guarda`, async () => {
      const m = await enviada();
      if (caso === 'destruida') m.f.destroy();
      else await saleLaSesion();
      m.q.flush({
        resultado: { documentosReabiertos: [{ documentoPorCobrarId: 'dc-1', saldo: 400 }] },
      });
      await new Promise((r) => setTimeout(r, 30));
      expect(m.c.respuesta).toBeNull();
    });
  }

  it('SPEC-POS-001, IT-185: lo respondido antes de cambiar la sesión se olvida', async () => {
    const m = await enviada();
    m.q.flush({ resultado: { documentosReabiertos: [] } });
    await asentar(m.f);
    expect(m.c.respuesta).not.toBeNull();
    await saleLaSesion();
    expect(m.c.respuesta).toBeNull();
  });

  it('SPEC-POS-001, IT-192: la reversa de la persona siguiente lleva otra operación y otros pagos', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    await saleLaSesion();
    await entraBeto(m.ctl);
    await asentar(m.f);
    m.c.motivoId.set('mo-1');
    void m.c.revertir(new Event('submit'));
    await asentar(m.f);
    interface Cuerpo {
      operacionId: string;
      reembolsos: { pagoId: string }[];
    }
    const a = m.q.request.body as Cuerpo;
    const q = m.ctl.expectOne(`${POS}/reembolsos`);
    const b = q.request.body as Cuerpo;
    expect(b.operacionId).not.toBe(a.operacionId);
    expect(b.reembolsos[0]?.pagoId).not.toBe(a.reembolsos[0]?.pagoId);
    // La anotación de quien envió primero sigue a su nombre.
    const diario = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
      usuarioId: string;
      documentoId: string;
    }[];
    // IT-285: la entrada es de la reversa de ese abono y de esa persona (literales propios: abono `ab-1`).
    expect(diario.map((e) => e.usuarioId)).toEqual(['ana', 'beto']);
    expect(diario.every((e) => e.documentoId.startsWith('rev:ab-1:'))).toBe(true);
    expect(diario[0]?.documentoId).not.toBe(diario[1]?.documentoId);
    m.ctl.match(() => true);
  });

  /** La sonda de la clave (H8, DEC-214): POST sin cuerpo a la ruta del envío original. */
  const esSonda = (url: string) => (r: { url: string; method: string; body: unknown }) =>
    r.url === url && r.method === 'POST' && r.body === null;

  it('DEC-214 C4, SPEC-CORE-002 §5.1: la reversa con la respuesta perdida queda anotada con la ruta de /pos/reembolsos', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    const diario = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
      ruta?: string;
    }[];
    expect(diario.map((e) => e.ruta)).toEqual(['reembolso']);
    m.ctl.match(() => true);
  });

  it('DEC-214 R5 y C4: tras un 404 de la consulta, la sonda va a /pos/reembolsos (no a /pos/cobros) con la misma clave', async () => {
    const m = await enviada();
    const clave = m.q.request.headers.get('Idempotency-Key');
    const pagoId = (m.q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    const ctlCobro = (m.c as unknown as { controlador: { consultar(): Promise<void> } })
      .controlador;
    const consulta = ctlCobro.consultar();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(esSonda(`${POS}/cobros`));
    const sonda = m.ctl.expectOne(esSonda(`${POS}/reembolsos`));
    expect(clave).toBeTruthy();
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(clave);
    sonda.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
    await consulta;
    await asentar(m.f);
    expect(localStorage.getItem('pos.diario-de-cobros') ?? '[]').toBe('[]');
    m.ctl.match(() => true);
  });

  /** IT-285: la pantalla se cierra con la reversa sin respuesta y se vuelve a abrir la del mismo abono. */
  async function reabierta(m: { ctl: HttpTestingController }) {
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    m.ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    m.ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    const c = f.componentInstance as unknown as Interno & { bloqueado(): boolean };
    const aviso = () =>
      (f.nativeElement as HTMLElement).querySelector('[data-aviso-anterior]')?.textContent?.trim();
    return { f, c, aviso, el: f.nativeElement as HTMLElement };
  }
  const esEnvio = (r: { url: string; body: unknown }) =>
    r.url === `${POS}/reembolsos` && r.body !== null;

  it('IT-285, DEC-214: al reabrir con una reversa de ese abono sin resolver lo avisa, bloquea y, con 404, sondea /pos/reembolsos; solo el «no» deja revertir', async () => {
    const m = await enviada();
    const clave = m.q.request.headers.get('Idempotency-Key');
    const pagoId = (m.q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    m.f.destroy();
    const r = await reabierta(m);
    expect(r.aviso()).toContain('sin confirmar');
    expect(r.c.bloqueado()).toBe(true);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({}, { status: 404, statusText: 'x' });
    await asentar(r.f);
    m.ctl.expectNone(esSonda(`${POS}/cobros`));
    const sonda = m.ctl.expectOne(esSonda(`${POS}/reembolsos`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(clave);
    sonda.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
    await asentar(r.f);
    expect(r.aviso()).toBe(AVISO_REVERSA_NO_QUEDO);
    expect(r.c.bloqueado()).toBe(false);
    r.c.motivoId.set('mo-1');
    void r.c.revertir(new Event('submit'));
    await asentar(r.f);
    const nueva = m.ctl.expectOne(esEnvio);
    expect(nueva.request.headers.get('Idempotency-Key')).not.toBe(clave);
    expect((nueva.request.body as { version: number }).version).toBe(7);
    // El envío termina: uno en el aire quedaría vivo en el módulo y las pruebas siguientes no sondearían ese abono.
    nueva.error(new ProgressEvent('error'));
    await asentar(r.f);
    m.ctl.match(() => true);
  });

  it('IT-290, C1 (BR-FIN-003): con la reversa sin respuesta, el panel habla de la reversa y nunca de cobrar', async () => {
    const m = await enviada();
    const pagoId = (m.q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    const el = m.f.nativeElement as HTMLElement;
    const texto = (s: string) => (el.querySelector(s)?.textContent ?? '').replace(/\s+/g, ' ');
    const sinSaber = texto('app-envio-sin-respuesta');
    expect(sinSaber).toContain('No sabemos si la reversa quedó registrada');
    expect(sinSaber).toContain('No vuelvas a revertir');
    expect(sinSaber).not.toMatch(/cobr/i);
    (el.querySelector('[data-consultar]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(esSonda(`${POS}/reembolsos`))
      .flush(
        { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
        { status: 400, statusText: 'Bad Request' },
      );
    await asentar(m.f);
    const no = texto('app-envio-sin-respuesta');
    expect(no).toContain('La reversa no quedó registrada');
    expect(no).toContain('El servidor confirmó que no recibió esa reversa.');
    expect(no).not.toMatch(/cobr/i);
  });

  it('IT-290 (IT-285-revision, M1): si otra pestaña viva tiene la reversa de ese abono, al abrir lo avisa, bloquea y no consulta', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    m.f.destroy();
    localStorage.clear();
    usarPestana(OTRA);
    anotarEnOtraPestana();
    usarPestana(MIA);
    const r = await reabierta(m);
    expect(r.aviso()).toBe(AVISO_REVERSA_EN_OTRA_PESTANA);
    expect(r.c.bloqueado()).toBe(true);
    expect((r.el.querySelector('[data-revertir]') as HTMLButtonElement).disabled).toBe(true);
    m.ctl.expectNone(`${POS}/pagos/pg-otra`);
    m.ctl.expectNone(esEnvio);
  });

  it('IT-290, C1: si otra pestaña toma la reversa con el panel ya abierto, al enviar no sale y el aviso no habla de un cobro', async () => {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const r = await reabierta({ ctl });
    expect(r.c.bloqueado()).toBe(false);
    usarPestana(OTRA);
    anotarEnOtraPestana();
    usarPestana(MIA);
    r.c.motivoId.set('mo-1');
    await r.c.revertir(new Event('submit'));
    await asentar(r.f);
    ctl.expectNone(esEnvio);
    expect(r.el.querySelector('[data-error]')?.textContent?.trim()).toBe(
      AVISO_REVERSA_EN_OTRA_PESTANA,
    );
  });

  it('IT-285: sin saber si la anterior quedó (sin red), no deja mandar otra; al consultar y saber que sí, la da por hecha sin devolver dos veces', async () => {
    const m = await enviada();
    const pagoId = (m.q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    m.f.destroy();
    const r = await reabierta(m);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).error(new ProgressEvent('error'));
    await asentar(r.f);
    expect(r.aviso()).toBe(AVISO_REVERSA_SIN_RESOLVER);
    expect(r.c.bloqueado()).toBe(true);
    // IT-290, C1: lo apartado habla de la reversa, en femenino.
    expect(r.el.querySelector('[data-sin-confirmar]')?.textContent).toContain(
      'No se pudo saber si quedó registrada',
    );
    r.c.motivoId.set('mo-1');
    void r.c.revertir(new Event('submit'));
    await asentar(r.f);
    m.ctl.expectNone(esEnvio);
    (r.el.querySelector('[data-consultar-anterior]') as HTMLButtonElement).click();
    await asentar(r.f);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({ pagoId, importe: -400 });
    await asentar(r.f);
    expect(r.el.querySelector('[data-revertido]')).not.toBeNull();
    m.ctl.expectNone(esEnvio);
  });
});

describe('Reversa de abono sin versión (IT-285; SPEC-FIN-001 §5.1)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });

  it('sin la versión del abono no sale la reversa y lo dice', async () => {
    const sinVersion: Record<string, unknown> = { ...ABONO };
    delete sinVersion['version'];
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: sinVersion } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      error: () => { mensaje: string } | null;
      revertir(e: Event): Promise<void>;
    };
    c.motivoId.set('mo-1');
    await c.revertir(new Event('submit'));
    await asentar(f);
    ctl.expectNone(`${POS}/reembolsos`);
    expect(c.error()?.mensaje).toContain('versión del abono');
  });
});

describe('Reversa de un abono liquidado con descuento (IT-1246 punto 8; SPEC-FIN-001 §15.7)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });

  async function abrir(abono: object) {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 700, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    return f.nativeElement as HTMLElement;
  }

  it('con descuento avisa que también se revierte y que solo se devuelve lo cobrado en dinero', async () => {
    const el = await abrir(ABONO_CON_DESCUENTO);
    const aviso = el.querySelector('[data-aviso-descuento]');
    expect(aviso?.textContent?.replace(/\s+/g, ' ').trim()).toBe(
      'Este abono se liquidó con un descuento de $100.00. Al revertirlo también se revierte el descuento: cada documento vuelve al saldo que tenía antes del abono y solo se devuelve lo cobrado en dinero.',
    );
    // Lo que se devuelve es solo el dinero (lo reembolsable que dice el servidor), no el dinero más el descuento.
    expect(el.querySelector('[data-pago] .cifra')?.textContent?.trim()).toBe('$700.00');
  });

  for (const [caso, abono] of [
    ['sin descuento', ABONO],
    ['con `descuento` nulo', { ...ABONO, descuento: null }],
    [
      'con descuento en 0.00',
      { ...ABONO, descuento: { ...ABONO_CON_DESCUENTO.descuento, importe: 0 } },
    ],
  ] as const)
    it(`${caso} no hay aviso de descuento`, async () => {
      const el = await abrir(abono);
      expect(el.querySelector('[data-pagos]')).not.toBeNull();
      expect(el.querySelector('[data-aviso-descuento]')).toBeNull();
      expect(el.textContent).not.toContain('descuento');
    });
});

describe('Entrada del diario de una reversa (IT-285)', () => {
  it('IT-285: la entrada del diario es una por abono y persona, cabe en el diario (64) y no es la del cobro del abono', () => {
    const a = entradaDeReversa('0190a1b2-0000-7000-8000-000000000001', 'ana');
    expect(a.length).toBeLessThanOrEqual(64);
    expect(a).not.toBe('0190a1b2-0000-7000-8000-000000000001');
    expect(a).toBe(entradaDeReversa('0190a1b2-0000-7000-8000-000000000001', 'ana'));
    expect(a).not.toBe(entradaDeReversa('0190a1b2-0000-7000-8000-000000000001', 'beto'));
    expect(a).not.toBe(entradaDeReversa('0190a1b2-0000-7000-8000-000000000002', 'ana'));
  });
});

describe('Contrato del abono', () => {
  it('IT-294, SPEC-FIN-001 §5.1: `Abono.version` es obligatoria en el tipo; si vuelve a ser opcional, no compila', () => {
    const obligatoria: undefined extends Abono['version'] ? false : true = true;
    expect(obligatoria).toBe(true);
  });
});
