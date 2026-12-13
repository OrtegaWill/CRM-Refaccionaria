import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { PosServicio, anotarCobro, anticiposSinResolver, cobrosSinResolver } from '@nucleo/pos';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
import {
  API,
  asentar,
  configurar,
  conSesion,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { routes } from '../app.routes';
import { AnticipoDetalle } from './anticipo-detalle';
import { Anticipos } from './anticipos';
import { ControladorDeCobro } from './cobro';
import type { DatosDelDialogoDeCobro } from './cobro-dialogo';

const DIARIO = 'ven.diario-de-dinero';
const ANTICIPO = `${VEN}/anticipos/an-1`;
const REEMBOLSOS = `${POS}/reembolsos`;
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const DETALLE = {
  id: 'an-1',
  folio: 'AN-000001',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  importe: 500,
  aplicado: 100,
  devuelto: 0,
  saldo: 400,
  estado: 'vigente',
  moneda: 'MXN',
  version: 2,
  creadoEn: '2026-12-03T10:00:00-06:00',
  aplicaciones: [],
};
const PAGO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 500,
  cambio: 0,
  reembolsado: 0,
  reembolsable: 500,
};
/** Una pestaña de prueba con su propio dueño: lo anotado por otro dueño con latido reciente es de otra pestaña viva. */
const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };
const tick = () => new Promise((r) => setTimeout(r));
const cortar = (q: { error(e: ProgressEvent, o: { status: number }): void }) =>
  q.error(new ProgressEvent('error'), { status: 0 });

/** IT-109: una pestaña cuya primera marca no se pudo escribir. */
function pestanaRota() {
  const lista = Promise.reject(new Error('QuotaExceededError'));
  lista.catch(() => undefined);
  return usarPestana({ dueno: () => 'rota', lista, vivaDe: async () => null });
}

describe('Anticipos: recibir (IT-101; SPEC-VEN-003 §5.1, DEC-188)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(limpiar);

  const CUERPO = {
    documentoTipo: 'ven.anticipo' as const,
    documentoId: 'an-1',
    pagos: [{ pagoId: 'pg-1', formaPagoId: 'f-1', importe: 600 }],
    anticipo: { importe: 500, clienteId: 'cl-1' },
  };

  async function controlador() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const c = new ControladorDeCobro(
      TestBed.inject(PosServicio),
      TestBed.inject(VentasServicio),
      () => 'ana',
      TestBed.inject(AnticiposServicio),
    );
    return { ctl, c };
  }

  it('BR-VEN-012: con la respuesta perdida repite la misma clave y el mismo cuerpo; no cobra dos veces', async () => {
    const m = await controlador();
    const envio = m.c.recibirAnticipo(CUERPO);
    await tick();
    const primero = m.ctl.expectOne(`${POS}/cobros`);
    expect(primero.request.body).toEqual(CUERPO);
    const clave = primero.request.headers.get('Idempotency-Key');
    expect(clave).toBeTruthy();
    cortar(primero);
    await envio;
    expect(m.c.fase()).toBe('por-confirmar');
    // El diario de anticipos no lo recoge la recuperación de las demás pantallas de cobro.
    expect(anticiposSinResolver('ana').map((e) => e.documentoId)).toEqual(['an-1']);
    expect(cobrosSinResolver('ana')).toEqual([]);

    await m.c.recibirAnticipo({ ...CUERPO, documentoId: 'an-2' });
    m.ctl.expectNone(`${POS}/cobros`);

    const otra = m.c.reintentar();
    await tick();
    const segundo = m.ctl.expectOne(`${POS}/cobros`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(CUERPO);
    segundo.flush(
      {
        documentoTipo: 'ven.anticipo',
        documentoId: 'an-1',
        folio: 'AN-000001',
        aplicado: 500,
        cambio: 100,
        pagos: [],
        turnoId: 't-1',
        anticipo: { id: 'an-1', folio: 'AN-000001', importe: 500, saldo: 500 },
      },
      { status: 201, statusText: 'Created' },
    );
    await otra;
    expect(m.c.fase()).toBe('registrado');
    expect(m.c.resuelto()?.cambio).toBe(100);
    expect(anticiposSinResolver('ana')).toEqual([]);
  });

  it('BR-VEN-012: la consulta da por recibido solo si existen el anticipo y su pago', async () => {
    const m = await controlador();
    const envio = m.c.recibirAnticipo(CUERPO);
    await tick();
    cortar(m.ctl.expectOne(`${POS}/cobros`));
    await envio;
    const consulta = m.c.consultar();
    await tick();
    m.ctl.expectOne(ANTICIPO).flush(DETALLE);
    await tick();
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await consulta;
    expect(m.c.fase()).toBe('registrado');
    expect(m.c.resuelto()?.folio).toBe('AN-000001');
  });

  it('BR-VEN-012: un 409 «ya registrado» no se da por bueno ni se cobra otra vez: se consulta el anticipo y su pago', async () => {
    const m = await controlador();
    const envio = m.c.recibirAnticipo(CUERPO);
    await tick();
    m.ctl
      .expectOne(`${POS}/cobros`)
      .flush({ codigo: 'ven.anticipo.ya_registrado' }, { status: 409, statusText: 'Conflict' });
    await tick();
    expect(anticiposSinResolver('ana').length).toBe(1);
    m.ctl.expectOne(ANTICIPO).flush(DETALLE);
    await tick();
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await envio;
    m.ctl.expectNone(`${POS}/cobros`);
    expect(m.c.fase()).toBe('registrado');
    expect(m.c.resuelto()?.folio).toBe('AN-000001');
    expect(anticiposSinResolver('ana')).toEqual([]);
  });
});

describe('Anticipos: recuperar tras recargar (IT-101; SPEC-VEN-003 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(limpiar);

  async function pantallaConPendiente() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'anticipo',
      clave: 'clave-1',
      documentoId: 'an-1',
      pagoIds: ['pg-1'],
    });
    const f = TestBed.createComponent(Anticipos);
    await vueltas(f);
    return { ctl, f };
  }
  async function vueltas(f: Parameters<typeof asentar>[0]) {
    for (let i = 0; i < 4; i++) {
      await asentar(f);
      await tick();
    }
  }
  const texto = (f: { nativeElement: HTMLElement }) =>
    (f.nativeElement.textContent ?? '').replace(/\s+/g, ' ');

  it('BR-VEN-012: si existen el anticipo y su pago lo dice y no vuelve a cobrar', async () => {
    const m = await pantallaConPendiente();
    m.ctl.expectOne(ANTICIPO).flush(DETALLE);
    await vueltas(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await vueltas(m.f);
    m.ctl.expectNone(`${POS}/cobros`);
    expect(texto(m.f)).toContain('sí quedó registrado: AN-000001');
    expect(anticiposSinResolver('ana')).toEqual([]);
    m.ctl.match(() => true);
  });

  it('BR-VEN-012: sin respuesta queda apartado, habla de anticipo y no deja recibir otro', async () => {
    const m = await pantallaConPendiente();
    cortar(m.ctl.expectOne(ANTICIPO));
    await vueltas(m.f);
    expect(texto(m.f)).toContain('Un anticipo anterior sin confirmar');
    expect(texto(m.f)).toContain('No vuelvas a recibir ese anticipo');
    expect(texto(m.f)).not.toContain('venta');
    (m.f.nativeElement.querySelector('[data-recibir]') as HTMLButtonElement).click();
    await vueltas(m.f);
    expect(texto(m.f)).toContain('No recibas otro');
    expect(document.querySelector('app-anticipo-recibir')).toBeNull();
    m.ctl.expectNone(`${POS}/cobros`);
    m.ctl.match(() => true);
  });

  it('BR-VEN-012: el anticipo en curso en otra pestaña viva no se consulta ni se borra, y no deja recibir otro', async () => {
    const anterior = usarPestana(MIA);
    try {
      const otra = {
        usuarioId: 'ana',
        tipo: 'anticipo',
        clave: 'clave-1',
        documentoId: 'an-1',
        pagoIds: ['pg-1'],
        dueno: 'otra-viva',
        latido: Date.now(),
      };
      localStorage.setItem('pos.diario-de-cobros', JSON.stringify([otra]));
      const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
      await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
      const f = TestBed.createComponent(Anticipos);
      await vueltas(f);
      ctl.expectNone(ANTICIPO);
      (f.nativeElement.querySelector('[data-recibir]') as HTMLButtonElement).click();
      await vueltas(f);
      expect(texto(f)).toContain('No recibas otro');
      expect(document.querySelector('app-anticipo-recibir')).toBeNull();
      ctl.expectNone(`${POS}/cobros`);
      expect(localStorage.getItem('pos.diario-de-cobros')).toContain('otra-viva');
      ctl.match(() => true);
    } finally {
      usarPestana(anterior);
    }
  });
});

describe('Anticipos: devolver (IT-101; SPEC-VEN-003 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(limpiar);

  async function detalle() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { anticipoId: 'an-1' } },
      {
        provide: RefSuperposicion,
        useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
      },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AnticipoDetalle);
    f.detectChanges();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(
        pagina([
          { id: 'mo-1', clave: 'M1', descripcion: 'Motivo de prueba', tipo: 'devolucionAnticipo' },
        ]),
      );
    await leer(ctl, f);
    const c = f.componentInstance as unknown as {
      texto: { set(v: string): void };
      motivoId: { set(v: string): void };
      modo: { set(v: string): void };
    };
    const devolver = async (importe: string, modo = 'dinero') => {
      c.modo.set(modo);
      c.texto.set(importe);
      c.motivoId.set('mo-1');
      await asentar(f);
      (f.nativeElement.querySelector('[data-devolver]') as HTMLButtonElement).click();
      await asentar(f);
    };
    return { ctl, f, devolver };
  }

  async function leer(ctl: HttpTestingController, f: Parameters<typeof asentar>[0]) {
    await asentar(f);
    ctl.expectOne(ANTICIPO).flush(DETALLE);
    await asentar(f);
    ctl
      .expectOne((r) => r.url === PAGOS && r.params.get('documentoTipo') === 'ven.anticipo')
      .flush({ pagos: [PAGO], turnoActual: { abierto: true, deDiaAnterior: false } });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
    await asentar(f);
  }

  it('BR-VEN-012: devuelve en dinero por /pos/reembolsos con el cuerpo exacto y, perdida la respuesta, no sale otra', async () => {
    const m = await detalle();
    await m.devolver('150.50');
    const q = m.ctl.expectOne(REEMBOLSOS);
    const cuerpo = q.request.body as { operacionId: string; reembolsos: { pagoId: string }[] };
    expect(esUuidV7(cuerpo.operacionId)).toBe(true);
    expect(q.request.body).toEqual({
      tipo: 'anticipo',
      operacionId: cuerpo.operacionId,
      anticipoId: 'an-1',
      motivoId: 'mo-1',
      version: 2,
      reembolsos: [
        {
          pagoId: cuerpo.reembolsos[0].pagoId,
          compensaAPagoId: 'pg-1',
          formaPagoId: 'f-1',
          importe: 150.5,
        },
      ],
    });
    expect(localStorage.getItem(DIARIO)).toContain(cuerpo.operacionId);
    cortar(q);
    await asentar(m.f);
    await m.devolver('10');
    m.ctl.expectNone(REEMBOLSOS);
    expect(m.f.nativeElement.querySelector('[data-por-confirmar]')).toBeTruthy();
  });

  it('BR-VEN-012: a saldo a favor va por /ven con el cuerpo exacto', async () => {
    const m = await detalle();
    await m.devolver('400', 'saldoFavor');
    const q = m.ctl.expectOne(`${ANTICIPO}/devolver`);
    const cuerpo = q.request.body as { devolucionId: string };
    expect(q.request.body).toEqual({
      devolucionId: cuerpo.devolucionId,
      importe: 400,
      motivoId: 'mo-1',
      version: 2,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    cortar(q);
    await asentar(m.f);
  });

  it('BR-VEN-012: tras recargar consulta el pago negativo antes de nada y no devuelve otra vez', async () => {
    const m = await detalle();
    await m.devolver('150.50');
    const q = m.ctl.expectOne(REEMBOLSOS);
    const pagoId = (q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    cortar(q);
    await asentar(m.f);
    m.f.destroy();

    const f = TestBed.createComponent(AnticipoDetalle);
    await asentar(f);
    await tick();
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({ pagoId });
    await tick();
    await leer(m.ctl, f);
    m.ctl.expectNone(REEMBOLSOS);
    expect(f.nativeElement.querySelector('[data-recuperada]')?.textContent).toContain(
      'sí quedó registrada',
    );
    expect(localStorage.getItem(DIARIO) ?? '').not.toContain(pagoId);
    // IT-110: lo recuperado ofrece imprimir su reembolso, como original.
    (f.nativeElement.querySelector('[data-imprimir-recuperado]') as HTMLButtonElement).click();
    await asentar(f);
    const impresion = m.ctl.expectOne((r) => r.url.startsWith(`${POS}/comprobantes/`));
    expect(impresion.request.params.get('copia')).toBe('false');
    impresion.flush({}, { status: 404, statusText: 'x' });
  });

  it('BR-VEN-012: con una devolución en curso en otra pestaña viva avisa, no consulta su pago y no deja devolver', async () => {
    const anterior = usarPestana(MIA);
    try {
      const otra = {
        usuarioId: 'ana',
        tipo: 'devolucionAnticipo',
        clave: 'k-otra',
        operacionId: 'dv-otra',
        documentoId: 'an-1',
        pagoIds: ['pg-otra'],
        dueno: 'otra-viva',
        latido: Date.now(),
      };
      localStorage.setItem(DIARIO, JSON.stringify([otra]));
      const m = await detalle();
      m.ctl.expectNone(`${POS}/pagos/pg-otra`);
      expect(m.f.nativeElement.querySelector('[data-otra-pestana]')).not.toBeNull();
      await m.devolver('100');
      m.ctl.expectNone(REEMBOLSOS);
      expect(localStorage.getItem(DIARIO)).toContain('dv-otra');
    } finally {
      usarPestana(anterior);
    }
  });

  it('BR-VEN-012: un 409 «ya registrada» se toma como éxito y se relee el saldo', async () => {
    const m = await detalle();
    await m.devolver('100', 'saldoFavor');
    m.ctl
      .expectOne(`${ANTICIPO}/devolver`)
      .flush({ codigo: 'ven.devolucion.ya_registrada' }, { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    await leer(m.ctl, m.f);
    expect(m.f.nativeElement.querySelector('[data-devuelto]')?.textContent).toContain(
      'ya estaba registrada',
    );
    m.ctl.expectNone(`${ANTICIPO}/devolver`);
  });

  it('el comprobante del anticipo se reimprime como copia', async () => {
    const m = await detalle();
    (m.f.nativeElement.querySelector('[data-reimprimir]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/an-1`);
    expect(q.request.params.get('copia')).toBe('true');
    expect(m.f.nativeElement.querySelector('[data-reimprimir-reembolso]')).toBeNull();
  });

  it('tras devolver en dinero ofrece el comprobante de reembolso: original y después copia', async () => {
    const m = await detalle();
    await m.devolver('150.50');
    m.ctl
      .expectOne(REEMBOLSOS)
      .flush(
        { resultado: { reembolsado: 150.5, saldoFavorGenerado: 0 } },
        { status: 201, statusText: 'Created' },
      );
    await asentar(m.f);
    await leer(m.ctl, m.f);
    for (const copia of ['false', 'true']) {
      (m.f.nativeElement.querySelector('[data-imprimir-reembolso]') as HTMLButtonElement).click();
      await asentar(m.f);
      const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/an-1`);
      expect(q.request.params.get('copia')).toBe(copia);
    }
  });

  it('no devuelve más que el saldo ni acepta coma', async () => {
    const m = await detalle();
    await m.devolver('400.01');
    await m.devolver('1,5');
    m.ctl.expectNone(REEMBOLSOS);
  });
});

describe('Bandera anticipos (IT-101)', () => {
  afterEach(limpiar);

  async function ir(anticipos: boolean) {
    const ctl = configurar(routes, { banderas: { venPos: true, anticipos } });
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    ctl
      .expectOne(`${API}/core/sesiones/permisos`)
      .flush({ permisos: permisos('ven.anticipo.recibir') });
    await tick();
    const h = await RouterTestingHarness.create();
    await h.navigateByUrl('/ventas/anticipos');
    for (let i = 0; i < 4; i++) {
      await asentar(h.fixture);
      await tick();
    }
    ctl.match(() => true);
    return TestBed.inject(Router).url;
  }

  it('apagada no hay ruta', async () => {
    expect(await ir(false)).not.toBe('/ventas/anticipos');
  });
  it('encendida, la ruta abre', async () => {
    expect(await ir(true)).toBe('/ventas/anticipos');
  });
});

describe('Anticipos sin marca de pestaña (IT-109)', () => {
  afterEach(limpiar);

  it('lo dice y no abre la captura ni envía', async () => {
    const anterior = pestanaRota();
    try {
      const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
      await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
      const f = TestBed.createComponent(Anticipos);
      f.detectChanges();
      await asentar(f);
      const el = f.nativeElement as HTMLElement;
      expect(el.querySelector('[data-aviso-anticipo]')?.textContent).toContain('Libera espacio');
      (el.querySelector('[data-recibir]') as HTMLButtonElement).click();
      await asentar(f);
      expect(document.querySelector('app-anticipo-recibir')).toBeNull();
      ctl.expectNone(`${POS}/cobros`);
      ctl.match(() => true);
    } finally {
      usarPestana(anterior);
    }
  });
});

/** Termina la sesión de quien estaba (como lo ve la pantalla, aunque siga viva). */
async function saleLaSesion() {
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  TestBed.tick();
  await new Promise((r) => setTimeout(r));
}

describe('Anticipos: recuperar al destruirse o cambiar la sesión (IT-185; SPEC-VEN-003 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
    localStorage.clear();
  });

  async function vueltas(f: Parameters<typeof asentar>[0]) {
    for (let i = 0; i < 4; i++) {
      await asentar(f);
      await tick();
    }
  }
  async function conDosPendientes() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    for (const n of ['1', '2'])
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'anticipo',
        clave: `clave-${n}`,
        documentoId: `an-${n}`,
        pagoIds: [`pg-${n}`],
      });
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    return { ctl, f: TestBed.createComponent(Anticipos) };
  }
  const latidos = () =>
    (JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as { latido?: number }[]).map(
      (e) => e.latido,
    );
  async function sinLatidos() {
    const antes = latidos();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(latidos()).toEqual(antes);
  }

  it('SPEC-POS-001, IT-185: destruida a media consulta, el ciclo no sigue ni deja latidos', async () => {
    const m = await conDosPendientes();
    await vueltas(m.f);
    const primera = m.ctl.expectOne(ANTICIPO);
    m.f.destroy();
    cortar(primera);
    await new Promise((r) => setTimeout(r, 30));
    m.ctl.expectNone(`${VEN}/anticipos/an-2`);
    await sinLatidos();
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-185: destruida antes de saber la pestaña, no consulta nada', async () => {
    const m = await conDosPendientes();
    m.f.destroy();
    await new Promise((r) => setTimeout(r, 30));
    m.ctl.expectNone(ANTICIPO);
    await sinLatidos();
  });

  it('SPEC-POS-001, IT-185: al cambiar la sesión el ciclo se corta y el aviso del anterior se borra', async () => {
    const m = await conDosPendientes();
    await vueltas(m.f);
    m.ctl.expectOne(ANTICIPO).flush(DETALLE);
    await vueltas(m.f);
    m.ctl.expectOne(`${POS}/pagos/pg-1`).flush({ pagoId: 'pg-1' });
    await vueltas(m.f);
    const segunda = m.ctl.expectOne(`${VEN}/anticipos/an-2`);
    expect(m.f.nativeElement.textContent).toContain('AN-000001');
    await saleLaSesion();
    cortar(segunda);
    await vueltas(m.f);
    expect(m.f.nativeElement.querySelector('[data-aviso-anticipo]')).toBeNull();
    await sinLatidos();
    m.ctl.match(() => true);
  });
});

describe('Anticipos: un diálogo que sobrevivió a su sesión no sigue (IT-192; SPEC-VEN-003 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  const CAPTURADO = { cliente: { id: 'cl-1', nombre: 'Cliente de prueba' }, importe: 500 };

  async function montar() {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(Anticipos);
    f.detectChanges();
    await asentar(f);
    const abiertos = vi.spyOn(TestBed.inject(SuperposicionServicio), 'abrirDialogo');
    (f.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[data-recibir]')?.click();
    await asentar(f);
    const recibir = abiertos.mock.results[0]?.value as RefSuperposicion<unknown>;
    /** El diálogo «Recibir anticipo», que sigue abierto, entrega su captura. */
    const capturar = () => recibir.cerrar(CAPTURADO);
    return { ctl, f, abiertos, capturar };
  }

  it('SPEC-POS-001, IT-192: la captura de recibir, cerrada en otra sesión, no abre el cobro', async () => {
    const m = await montar();
    await saleLaSesion();
    m.capturar();
    await asentar(m.f);
    expect(m.abiertos).toHaveBeenCalledTimes(1);
    m.ctl.match(() => true);
  });

  it('SPEC-POS-001, IT-192: el diálogo de cobro del anticipo no recibe dinero en otra sesión', async () => {
    const m = await montar();
    m.capturar();
    await asentar(m.f);
    const datos = (m.abiertos.mock.calls[1]?.[1] as { datos: DatosDelDialogoDeCobro }).datos;
    const recibir = vi.spyOn(
      (m.f.componentInstance as unknown as { controlador: ControladorDeCobro }).controlador,
      'recibirAnticipo',
    );
    await saleLaSesion();
    await datos.enviar([{ pagoId: 'pg-1', formaPagoId: 'f-1', importe: 500 }]);
    expect(recibir).not.toHaveBeenCalled();
    m.ctl.expectNone(`${POS}/cobros`);
    m.ctl.match(() => true);
  });
});

describe('Anticipos: orden de taller (IT-569; SPEC-TAL-004 §6.1, T6)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  const CLIENTE = { id: 'cl-1', nombre: 'Cliente de prueba' };

  async function enviado(origen: { origenTipo?: string; origenId?: string }) {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(Anticipos);
    f.detectChanges();
    await asentar(f);
    const abiertos = vi.spyOn(TestBed.inject(SuperposicionServicio), 'abrirDialogo');
    (f.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[data-recibir]')?.click();
    await asentar(f);
    expect(abiertos.mock.calls[0]?.[1].datos).toEqual({ conOrdenDeTaller: true });
    const recibir = vi
      .spyOn(
        (f.componentInstance as unknown as { controlador: ControladorDeCobro }).controlador,
        'recibirAnticipo',
      )
      .mockResolvedValue();
    (abiertos.mock.results[0]?.value as RefSuperposicion<unknown>).cerrar({
      cliente: CLIENTE,
      importe: 500,
      ...origen,
    });
    await asentar(f);
    const datos = (abiertos.mock.calls[1]?.[1] as { datos: DatosDelDialogoDeCobro }).datos;
    await datos.enviar([{ pagoId: 'pg-1', formaPagoId: 'f-1', importe: 500 }]);
    ctl.match(() => true);
    return recibir.mock.calls[0]?.[0].anticipo;
  }

  it('el cobro lleva el origen de la orden elegida', async () => {
    expect(await enviado({ origenTipo: 'tal.orden', origenId: 'or-2' })).toEqual({
      importe: 500,
      clienteId: 'cl-1',
      origenTipo: 'tal.orden',
      origenId: 'or-2',
    });
  });

  it('sin orden no manda origen', async () => {
    expect(await enviado({})).toEqual({ importe: 500, clienteId: 'cl-1' });
  });
});
