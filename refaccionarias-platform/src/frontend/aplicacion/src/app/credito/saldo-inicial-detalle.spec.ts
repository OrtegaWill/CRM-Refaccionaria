import { TestBed } from '@angular/core/testing';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import {
  CON_AUTORIZACION,
  PRESENTADOR_REAL,
  atender428,
  elegirOpcion,
  solicitud428,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CARGA, FIN, MOTIVO_DE_SALDO, PARTIDA_CARGO } from './datos-de-prueba';
import { SaldoInicialDetalle } from './saldo-inicial-detalle';

const SI = `${FIN}/saldos-iniciales`;
const DETALLE = `${SI}/ca-1?pagina=1&tamano=50`;
const APLICADA = { ...CARGA, estado: 'aplicada', acciones: ['revertir'] };
const MOTIVOS = `${API}/core/catalogos/motivos`;
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-7/;

async function montar(carga: object = APLICADA, p = ['fin.saldo_inicial.cargar'], con428 = false) {
  const datos = [
    { provide: DATOS_SUPERPOSICION, useValue: { id: 'ca-1' } },
    { provide: RefSuperposicion, useValue: { cerrar: () => undefined, intentarCerrar: () => 0 } },
  ];
  const ctl = con428
    ? configurar([], CON_AUTORIZACION, [PRESENTADOR_REAL, ...datos])
    : configurar([], {}, datos);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(SaldoInicialDetalle);
  await asentar(f);
  ctl.expectOne(DETALLE).flush(carga);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

const el = <T extends Element = HTMLButtonElement>(m: Montaje, s: string) =>
  m.el.querySelector(s) as unknown as T;

async function pulsar(m: Montaje, s: string) {
  el(m, s).click();
  await asentar(m.f);
}

async function responderMotivos(m: Montaje, motivos: object[] = [MOTIVO_DE_SALDO]) {
  const r = m.ctl.expectOne((x) => x.url === MOTIVOS);
  expect(r.request.params.get('tipo')).toBe('reversaSaldoInicial');
  r.flush(pagina(motivos, 200));
  await asentar(m.f);
}

async function abrirReversa(m: Montaje, s = '[data-revertir-carga]') {
  await pulsar(m, s);
  await responderMotivos(m);
  await elegirOpcion(() => asentar(m.f), m.el, 'Motivo de la reversa', 'Motivo de prueba');
}

const releer = async (m: Montaje, carga: object) => {
  m.ctl.expectOne(DETALLE).flush(carga);
  await asentar(m.f);
};

describe('Detalle de una carga de saldos iniciales y sus reversas (IT-225; SPEC-FIN-001 §14.2 R9, §14.4)', () => {
  afterEach(limpiar);

  it('muestra totales, resumen por cliente y partidas con los importes del servidor', async () => {
    const m = await montar();
    expect(el(m, '[data-por-cobrar]').textContent).toContain('$800.30');
    expect(el(m, '[data-a-favor]').textContent).toContain('$50.20');
    expect(el(m, '[data-resumen-clientes]').textContent).toContain('Cliente de prueba');
    const filas = [...m.el.querySelectorAll('[data-partida]')].map((x) => x.textContent ?? '');
    expect(filas[0]).toContain('ANT-0001');
    expect(filas[0]).toContain('Cliente de prueba');
    expect(filas[1]).toContain('Revertida');
  });

  it('sin fin.saldo_inicial.cargar no se ofrece ninguna reversa, aunque la carga traiga la acción (§14.5)', async () => {
    const m = await montar(APLICADA, [
      'fin.credito.administrar',
      'fin.abono.registrar',
      'fin.saldo_inicial.autorizar_reversa',
    ]);
    expect(el(m, '[data-revertir-carga]')).toBeNull();
    expect(el(m, '[data-revertir-partida]')).toBeNull();
  });

  it('la reversa de la carga solo con `acciones`; la de partida, solo en una carga aplicada y viva', async () => {
    const sin = await montar({ ...APLICADA, acciones: [] });
    expect(el(sin, '[data-revertir-carga]')).toBeNull();
    // Una partida viva se puede pedir aunque otra ya se haya tocado; la revertida, no.
    expect(sin.el.querySelectorAll('[data-revertir-partida]').length).toBe(1);
    limpiar();
    TestBed.resetTestingModule();
    const simulada = await montar({ ...CARGA, estado: 'simulada' });
    expect(el(simulada, '[data-revertir-partida]')).toBeNull();
  });

  it('sin motivos configurados no se revierte y lo dice: no se inventa ninguno (P-SI-7)', async () => {
    const m = await montar();
    await pulsar(m, '[data-revertir-carga]');
    await responderMotivos(m, []);
    expect(el(m, '[data-sin-motivos]').textContent).toContain('motivos de reversa');
    expect(el(m, '[data-confirmar-reversa]').disabled).toBe(true);
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('sin elegir motivo no sale nada', async () => {
    const m = await montar();
    await pulsar(m, '[data-revertir-carga]');
    await responderMotivos(m);
    await pulsar(m, '[data-confirmar-reversa]');
    expect(m.el.textContent).toContain('Elige el motivo.');
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('revierte la carga: cuerpo exacto { operacionId, motivoId, version }, con clave, y vuelve a leer', async () => {
    const m = await montar();
    await abrirReversa(m);
    await pulsar(m, '[data-confirmar-reversa]');
    const r = m.ctl.expectOne(`${SI}/ca-1/revertir`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({
      operacionId: expect.stringMatching(UUID),
      motivoId: 'mo-1',
      version: 3,
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ ...CARGA, estado: 'revertida' });
    await asentar(m.f);
    await releer(m, { ...CARGA, estado: 'revertida', version: 4 });
    expect(el(m, '[data-reversa]')).toBeNull();
    expect(el(m, '[data-revertir-carga]')).toBeNull();
  });

  it('revierte una partida por su ruta; el 428 lo atiende el interceptor con la misma clave', async () => {
    const m = await montar(APLICADA, undefined, true);
    await abrirReversa(m, '[data-revertir-partida]');
    expect(el(m, '[data-reversa]').textContent).toContain(PARTIDA_CARGO.referencia);
    await pulsar(m, '[data-confirmar-reversa]');
    const a = await atender428(
      m.ctl,
      `${SI}/partidas/pa-1/revertir`,
      solicitud428('fin.saldo_inicial.autorizar_reversa', 500.1, 'importe'),
    );
    expect(a.reenvio.request.headers.get('Idempotency-Key')).toBe(a.clave);
    expect(a.reenvio.request.body).toEqual({
      ...(a.cuerpoOriginal as object),
      autorizacionId: 'sol-1',
    });
    a.reenvio.flush(APLICADA);
    await asentar(m.f);
    await releer(m, APLICADA);
  });

  it('la reversa de partida envía la versión de la partida, y tras un 409 la nueva (§14.3)', async () => {
    const m = await montar();
    await abrirReversa(m, '[data-revertir-partida]');
    expect(el(m, '[data-reversa]').textContent).toContain('de Cliente de prueba');
    await pulsar(m, '[data-confirmar-reversa]');
    const r = m.ctl.expectOne(`${SI}/partidas/pa-1/revertir`);
    expect(r.request.body.version).toBe(11);
    r.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    await releer(m, { ...APLICADA, partidas: [{ ...PARTIDA_CARGO, version: 13 }] });
    await abrirReversa(m, '[data-revertir-partida]');
    await pulsar(m, '[data-confirmar-reversa]');
    expect(m.ctl.expectOne(`${SI}/partidas/pa-1/revertir`).request.body.version).toBe(13);
  });

  it('con aplicaciones vigentes lo explica y vuelve a leer, sin reenviar', async () => {
    const m = await montar();
    await abrirReversa(m);
    await pulsar(m, '[data-confirmar-reversa]');
    m.ctl.expectOne(`${SI}/ca-1/revertir`).flush(
      {
        codigo: 'fin.saldo_inicial.con_aplicaciones',
        pendientes: [
          {
            partidaId: 'pa-1',
            origen: { tipo: 'fin.abono', id: 'ab-7' },
            folio: 'AB-000007',
            importe: 120.45,
          },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    await releer(m, { ...APLICADA, acciones: [] });
    expect(el(m, '[data-error]').textContent).toContain('Primero revierte');
    expect(el(m, '[data-pendiente]').textContent?.trim()).toBe(
      'Abono AB-000007, $120.45 (partida ANT-0001)',
    );
    expect(el(m, '[data-reversa]')).toBeNull();
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('un 409 de versión se resuelve releyendo; la siguiente reversa lleva la versión nueva', async () => {
    const m = await montar();
    await abrirReversa(m);
    await pulsar(m, '[data-confirmar-reversa]');
    m.ctl
      .expectOne(`${SI}/ca-1/revertir`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    await releer(m, { ...APLICADA, version: 9 });
    await abrirReversa(m);
    await pulsar(m, '[data-confirmar-reversa]');
    expect(m.ctl.expectOne(`${SI}/ca-1/revertir`).request.body.version).toBe(9);
  });

  it('respuesta perdida: se repite el mismo envío con la misma clave', async () => {
    const m = await montar();
    await abrirReversa(m);
    await pulsar(m, '[data-confirmar-reversa]');
    const primero = m.ctl.expectOne(`${SI}/ca-1/revertir`);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(el(m, '[data-confirmar-reversa]').disabled).toBe(true);
    expect(el(m, '[data-revertir-partida]')).toBeNull();
    await pulsar(m, '[data-reintentar]');
    const segundo = m.ctl.expectOne(`${SI}/ca-1/revertir`);
    expect(segundo.request.body).toEqual(primero.request.body);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    segundo.flush({ ...CARGA, estado: 'revertida' });
    await asentar(m.f);
    await releer(m, { ...CARGA, estado: 'revertida' });
    expect(el(m, '[data-por-confirmar]')).toBeNull();
  });

  it('pagina el detalle con pagina y tamano', async () => {
    const llena = Array.from({ length: 50 }, (_, i) => ({ ...PARTIDA_CARGO, id: `pa-${i}` }));
    const m = await montar({ ...APLICADA, partidas: llena });
    await pulsar(m, '[data-siguiente]');
    m.ctl.expectOne(`${SI}/ca-1?pagina=2&tamano=50`).flush({ ...APLICADA, partidas: [] });
    await asentar(m.f);
    expect(el(m, '[data-pagina]').textContent).toContain('Página 2');
    expect(el(m, '[data-siguiente]').disabled).toBe(true);
    await pulsar(m, '[data-anterior]');
    await releer(m, APLICADA);
  });

  it('desde la página 2 conserva los nombres leídos y nunca muestra identificadores', async () => {
    const llena = Array.from({ length: 50 }, (_, i) => ({ ...PARTIDA_CARGO, id: `pa-${i}` }));
    const m = await montar({ ...APLICADA, partidas: llena });
    await pulsar(m, '[data-siguiente]');
    m.ctl.expectOne(`${SI}/ca-1?pagina=2&tamano=50`).flush({
      ...APLICADA,
      resumenPorCliente: [],
      partidas: [PARTIDA_CARGO, { ...PARTIDA_CARGO, id: 'pa-77', terceroId: 't-oculto' }],
    });
    await asentar(m.f);
    const filas = [...m.el.querySelectorAll('[data-partida]')].map((x) => x.textContent ?? '');
    expect(filas[0]).toContain('Cliente de prueba');
    expect(filas[1]).toContain('Cliente no incluido en las páginas leídas');
    expect(m.el.textContent).not.toContain('t-oculto');
  });

  it('una carga que no existe se dice como error y se puede reintentar', async () => {
    const datos = [
      { provide: DATOS_SUPERPOSICION, useValue: { id: 'ca-1' } },
      { provide: RefSuperposicion, useValue: {} },
    ];
    const ctl = configurar([], {}, datos);
    await conSesion(ctl, permisos('fin.saldo_inicial.cargar'));
    const f = TestBed.createComponent(SaldoInicialDetalle);
    await asentar(f);
    ctl.expectOne(DETALLE).flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(f);
    const raiz = f.nativeElement as HTMLElement;
    (raiz.querySelector('[data-reintentar-carga]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(DETALLE).flush(CARGA);
  });

  it('axe, con la reversa abierta', async () => {
    const m = await montar();
    await abrirReversa(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
