import { TestBed } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import type { Pestana } from '@nucleo/comun/pestana';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  campoPorEtiqueta,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { capa } from '../../pruebas/aplicacion';
import { Documentos } from './documentos';
import { CancelacionPanel } from './cancelacion-panel';
import { DevolucionPanel } from './devolucion-panel';
import { repartirReembolso } from './reembolsos';

const DIARIO = 'ven.diario-de-dinero';
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
const CANCELAR = `${VEN}/documentos/doc-1/cancelar`;
const CALCULAR = `${VEN}/devoluciones/calcular`;
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'cancelacionVenta',
  activo: true,
};
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 100,
  reembolsable: 206.24,
};
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidad: 3,
      cantidadDevuelta: 2,
      importe: 306.24,
    },
  ],
};
const TURNO = { abierto: true, deDiaAnterior: false };

/** Una pestaña de prueba: su dueño, cuándo está lista y qué dueños siguen vivos. */
const pestanaDe = (
  dueno: string,
  lista: Promise<void> = Promise.resolve(),
  vivos?: Set<string>,
): Pestana => ({
  dueno: () => dueno,
  lista,
  vivaDe: async (d) => (vivos ? vivos.has(d) : null),
});

const entrada = (dueno: string, operacionId: string, extra: object = {}) => ({
  usuarioId: 'ana',
  tipo: 'cancelacion',
  clave: 'k-antes',
  operacionId,
  documentoId: 'doc-1',
  pagoIds: ['pg-perdido'],
  dueno,
  latido: dueno === 'dueno-muerto' ? Date.now() - 200_000 : Date.now(),
  ...extra,
});

describe('Cancelar una venta y devolver con reembolso (IT-042; SPEC-VEN-003, SPEC-POS-001)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function cancelacion(pagos: object[] = [], motivos: object[] = [MOTIVO]) {
    const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } });
    await conSesion(ctl, permisos('ven.venta.cancelar', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(CancelacionPanel);
    f.componentRef.setInput('doc', { ...DOC, lineas: [] });
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina(motivos));
    await asentar(f);
    ctl.expectOne((r) => r.url === PAGOS).flush({ pagos, turnoActual: TURNO });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as { motivoId: { set(v: string): void } };
    const cancelar = async () => {
      c.motivoId.set('mo-1');
      await asentar(f);
      (el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).click();
      await asentar(f);
    };
    return { f, ctl, el, cancelar, c };
  }

  it('BR-VEN-009: sin dinero de caja cancela por /ven con el cuerpo exacto y una clave', async () => {
    const m = await cancelacion();
    await m.cancelar();
    const q = m.ctl.expectOne(CANCELAR);
    const cuerpo = q.request.body as { cancelacionId: string };
    expect(esUuidV7(cuerpo.cancelacionId)).toBe(true);
    expect(q.request.body).toEqual({
      cancelacionId: cuerpo.cancelacionId,
      motivoId: 'mo-1',
      version: 3,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      cancelacionId: cuerpo.cancelacionId,
      documentoId: 'doc-1',
      folio: 'A-000123',
      estado: 'cancelado',
      importeCancelado: 306.24,
      version: 4,
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-cancelada]')).not.toBeNull();
    expect(localStorage.getItem(DIARIO)).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('BR-VEN-009, criterio 6: sin motivos configurados lo dice y no deja cancelar', async () => {
    const m = await cancelacion([], []);
    expect(m.el.querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((m.el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('SPEC-POS-001: con dinero, reembolsa por /pos con el importe reembolsable del servidor, no uno calculado aquí', async () => {
    const m = await cancelacion([EFECTIVO]);
    await m.cancelar();
    const q = m.ctl.expectOne(REEMBOLSOS);
    const b = q.request.body as { operacionId: string; reembolsos: { pagoId: string }[] };
    expect(q.request.body).toEqual({
      tipo: 'cancelacion',
      operacionId: b.operacionId,
      documentoId: 'doc-1',
      motivoId: 'mo-1',
      version: 3,
      reembolsos: [
        {
          pagoId: b.reembolsos[0].pagoId,
          compensaAPagoId: 'pg-1',
          formaPagoId: 'f-1',
          importe: 206.24,
        },
      ],
    });
    m.ctl.expectNone(CANCELAR);
  });

  it('criterio 2 (L27, L29): respuesta perdida de un reembolso: mismo envío, misma clave, nunca dinero dos veces', async () => {
    const m = await cancelacion([EFECTIVO]);
    await m.cancelar();
    const q1 = m.ctl.expectOne(REEMBOLSOS);
    const clave = q1.request.headers.get('Idempotency-Key');
    const cuerpo = q1.request.body as { operacionId: string; reembolsos: { pagoId: string }[] };
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    // El diario guarda solo identificadores.
    const guardado = JSON.parse(localStorage.getItem(DIARIO) ?? '[]') as Record<string, unknown>[];
    expect(Object.keys(guardado[0]).sort()).toEqual(
      [
        'clave',
        'documentoId',
        'dueno',
        'latido',
        'operacionId',
        'pagoIds',
        'tipo',
        'usuarioId',
      ].sort(),
    );
    expect(guardado[0]['pagoIds']).toEqual([cuerpo.reembolsos[0].pagoId]);
    // Los identificadores son UUIDv7 al azar: el monto va con punto y decimales para no casar con ellos (IT-071, 5j).
    expect(localStorage.getItem(DIARIO)).not.toMatch(/206\.24|importe|Efectivo/);
    // Nada más sale.
    expect((m.el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).disabled).toBe(true);
    (m.el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(REEMBOLSOS);
    // Reintentar manda exactamente lo mismo, con la misma clave, cuantas veces haga falta.
    for (let i = 0; i < 2; i++) {
      boton(m.el, 'Reintentar con los mismos datos')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(REEMBOLSOS);
      expect(q.request.body).toEqual(cuerpo);
      expect(q.request.headers.get('Idempotency-Key')).toBe(clave);
      if (i === 0) q.error(new ProgressEvent('error'));
      else
        q.flush({
          tipo: 'cancelacion',
          operacionId: cuerpo.operacionId,
          documentoId: 'doc-1',
          folio: 'A-000123',
          importeAReembolsar: 206.24,
          reembolsos: [],
          resultado: {
            cancelacionId: cuerpo.operacionId,
            documentoId: 'doc-1',
            folio: 'A-000123',
            estado: 'cancelado',
            importeCancelado: 306.24,
            reembolsado: 206.24,
            version: 4,
          },
        });
      await asentar(m.f);
    }
    expect(m.el.querySelector('[data-cancelada]')?.textContent).toContain('$206.24');
    expect(localStorage.getItem(DIARIO)).toBeNull();
  });

  it('criterio 2: el 409 pos.pago.ya_registrado es un éxito, no se manda otro reembolso', async () => {
    const m = await cancelacion([EFECTIVO]);
    let recargo = 0;
    m.f.componentInstance.recargar.subscribe(() => recargo++);
    await m.cancelar();
    m.ctl
      .expectOne(REEMBOLSOS)
      .flush({ codigo: 'pos.pago.ya_registrado' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(recargo).toBe(1);
    expect(m.el.querySelector('[data-error]')).toBeNull();
    m.ctl.expectNone(REEMBOLSOS);
  });

  it('criterio 2 y H8: «consultar» de un reembolso: un 404 se sondea; «cuerpo distinto» y 200 cierran sin reenviar', async () => {
    const m = await cancelacion([EFECTIVO]);
    await m.cancelar();
    const q1 = m.ctl.expectOne(REEMBOLSOS);
    const { reembolsos } = q1.request.body as { reembolsos: { pagoId: string }[] };
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    boton(m.el, 'Consultar si ya se registró')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${POS}/pagos/${reembolsos[0].pagoId}`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    const sonda = m.ctl.expectOne((r) => r.url === REEMBOLSOS && r.body === null);
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    sonda.flush(
      { codigo: 'core.idempotencia.cuerpo_distinto' },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${reembolsos[0].pagoId}`).flush({ pagoId: reembolsos[0].pagoId });
    await asentar(m.f);
    m.ctl.expectNone(REEMBOLSOS);
    expect(m.el.querySelector('[data-no-registrada]')).toBeNull();
    expect(localStorage.getItem(DIARIO)).toBeNull();
  });

  it('H8 (R3): con el 400 de la sonda no quedó registrada y ya no se ofrece repetir el mismo envío', async () => {
    const m = await cancelacion([EFECTIVO]);
    await m.cancelar();
    const q1 = m.ctl.expectOne(REEMBOLSOS);
    const { reembolsos } = q1.request.body as { reembolsos: { pagoId: string }[] };
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    boton(m.el, 'Consultar si ya se registró')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${POS}/pagos/${reembolsos[0].pagoId}`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    m.ctl
      .expectOne((r) => r.url === REEMBOLSOS && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-no-registrada]')).not.toBeNull();
    expect(boton(m.el, 'Repetirla')).toBeFalsy();
    expect(localStorage.getItem(DIARIO)).toBeNull();
    m.ctl.expectNone(REEMBOLSOS);
  });

  describe('después de recargar (diario común, clave propia)', () => {
    async function montarRecargada(dueno: string, pestana?: Pestana) {
      localStorage.setItem(DIARIO, JSON.stringify([entrada(dueno, 'can-perdida')]));
      const anterior = pestana ? usarPestana(pestana) : null;
      const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } });
      await conSesion(ctl, permisos('ven.venta.cancelar', 'pos.cobro.registrar'));
      const f = TestBed.createComponent(CancelacionPanel);
      f.componentRef.setInput('doc', { ...DOC, lineas: [] });
      f.detectChanges();
      ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement, anterior };
    }

    it('criterio 2: un reembolso perdido se consulta por su pagoId y 200 es que el dinero ya salió: no se repite', async () => {
      const m = await montarRecargada('dueno-muerto');
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).flush({ pagoId: 'pg-perdido' });
      await asentar(m.f);
      m.ctl.expectNone(REEMBOLSOS);
      m.ctl.expectNone(CANCELAR);
      expect(m.el.querySelector('[data-recuperada]')?.textContent).toContain('sí quedó registrada');
      expect(localStorage.getItem(DIARIO)).toBeNull();
    });

    it('criterio 2: una consulta «desconocida» NO resuelve la entrada: sigue sin resolver', async () => {
      const m = await montarRecargada('dueno-muerto');
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).flush({}, { status: 500, statusText: 'x' });
      await asentar(m.f);
      expect(localStorage.getItem(DIARIO)).toContain('can-perdida');
      expect(m.el.querySelector('[data-recuperada]')?.textContent).toContain(
        'No se pudo comprobar',
      );
    });

    it('criterio 2: lo que otra pestaña viva tiene en curso no se consulta ni se borra; avisa y bloquea', async () => {
      const anterior = usarPestana(pestanaDe('mia'));
      try {
        const m = await montarRecargada('otra-viva', pestanaDe('mia'));
        m.ctl.expectNone(`${POS}/pagos/pg-perdido`);
        expect(localStorage.getItem(DIARIO)).toContain('can-perdida');
        expect(m.el.querySelector('[data-otra-pestana]')).not.toBeNull();
        expect((m.el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).disabled).toBe(
          true,
        );
      } finally {
        usarPestana(anterior);
      }
    });

    it('criterio 2: «Comprobar de nuevo»: la otra pestaña se cerró (Web Locks) y se recupera al instante', async () => {
      const vivos = new Set(['otra-viva']);
      const anterior = usarPestana(pestanaDe('mia', Promise.resolve(), vivos));
      try {
        const m = await montarRecargada('otra-viva');
        m.ctl.expectNone(`${POS}/pagos/pg-perdido`);
        vivos.delete('otra-viva');
        boton(m.el, 'Comprobar de nuevo')?.click();
        await asentar(m.f);
        m.ctl.expectOne(`${POS}/pagos/pg-perdido`).flush({ pagoId: 'pg-perdido' });
        await asentar(m.f);
        expect(m.el.querySelector('[data-otra-pestana]')).toBeNull();
        expect(localStorage.getItem(DIARIO)).toBeNull();
      } finally {
        usarPestana(anterior);
      }
    });
  });

  it('criterio 2: la espera de la identidad de la pestaña está en la operación: sin ella no se anota ni sale nada', async () => {
    let lista!: () => void;
    const m = await cancelacion([EFECTIVO]);
    const anterior = usarPestana(pestanaDe('mia', new Promise<void>((r) => (lista = r))));
    try {
      await m.cancelar();
      m.ctl.expectNone(REEMBOLSOS);
      expect(localStorage.getItem(DIARIO)).toBeNull();
      // Un segundo clic mientras espera no manda otra cosa.
      (m.el.querySelector('[data-cancelar-venta]') as HTMLButtonElement).click();
      lista();
      await asentar(m.f);
      m.ctl.expectOne(REEMBOLSOS);
      expect(localStorage.getItem(DIARIO)).toContain('"tipo":"cancelacion"');
    } finally {
      usarPestana(anterior);
    }
  });
});

describe('Devolver con reembolso (IT-042, criterios 1, 3 y 4; SPEC-VEN-003 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const CALCULO = {
    documentoId: 'doc-1',
    folio: 'A-000123',
    fechaDocumento: '2026-12-02',
    diasTranscurridos: 1,
    plazoDias: 14,
    fueraDePlazo: false,
    lineas: [
      {
        lineaId: 'l-1',
        vendida: 3,
        devueltaAntes: 2,
        devolvible: 1,
        cantidad: 1,
        importe: 117.5,
        base: 101.29,
        impuestos: [],
        destino: 'vendible',
      },
    ],
    importeDevolucion: 117.5,
    desglose: {
      absorbidoPorSaldoPendiente: 0,
      absorbidoPorCredito: 0,
      aResolver: 117.5,
      aPagosDeCaja: 117.5,
      aSaldoFavorAplicado: 0,
      aAnticipos: 0,
    },
    requiereAutorizacion: [],
    version: 3,
  };

  async function devolucion() {
    const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } });
    await conSesion(ctl, permisos('ven.devolucion.registrar', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ ...MOTIVO, tipo: 'devolucionVenta' }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      destinos: { set(v: object): void };
    };
    return { f, ctl, el, c };
  }

  it('criterio 1: pide el cálculo con solo línea, cantidad y destino, y muestra el importe del servidor', async () => {
    const m = await devolucion();
    m.c.destinos.set({ 'l-1': 'vendible' });
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await asentar(m.f);
    const q = await vi.waitFor(() => m.ctl.expectOne(CALCULAR));
    expect(q.request.body).toEqual({
      documentoId: 'doc-1',
      lineas: [{ lineaId: 'l-1', cantidad: 1, destino: 'vendible' }],
      resolucion: 'reembolso',
    });
    q.flush(CALCULO);
    await asentar(m.f);
    expect(m.el.querySelector('[data-importe-devolucion]')?.textContent).toContain('$117.50');
    m.ctl
      .expectOne((r) => r.url === PAGOS)
      .flush({ pagos: [{ ...EFECTIVO, reembolsable: 306.24 }], turnoActual: TURNO });
    m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'EFE' }]));
    await asentar(m.f);
    // El reembolso es lo que dijo el servidor, no cantidad por precio.
    m.c.motivoId.set('mo-1');
    await asentar(m.f);
    (m.el.querySelector('[data-registrar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const r = m.ctl.expectOne(REEMBOLSOS);
    const b = r.request.body as { operacionId: string; reembolsos: { pagoId: string }[] };
    expect(r.request.body).toEqual({
      tipo: 'devolucion',
      operacionId: b.operacionId,
      documentoId: 'doc-1',
      motivoId: 'mo-1',
      version: 3,
      lineas: [{ lineaId: 'l-1', cantidad: 1, destino: 'vendible' }],
      reembolsos: [
        {
          pagoId: b.reembolsos[0].pagoId,
          compensaAPagoId: 'pg-1',
          formaPagoId: 'f-1',
          importe: 117.5,
        },
      ],
    });
  });

  it('IT-054: la referencia del reembolso con tarjeta viaja con el pago de la tarjeta y solo con él (respuesta real: forma por clave)', async () => {
    const m = await devolucion();
    m.c.destinos.set({ 'l-1': 'vendible' });
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await asentar(m.f);
    (await vi.waitFor(() => m.ctl.expectOne(CALCULAR))).flush(CALCULO);
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === PAGOS)
      .flush({
        pagos: [
          { ...EFECTIVO, reembolsable: 100 },
          {
            ...EFECTIVO,
            pagoId: 'pg-2',
            formaPagoId: 'tarjeta',
            descripcion: 'Tarjeta',
            reembolsable: 100,
          },
        ],
        turnoActual: TURNO,
      });
    m.ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(
        pagina([
          { id: 'f-1', clave: 'f-1' },
          { id: 'f-2', clave: 'tarjeta', requiereReferencia: true },
        ]),
      );
    await asentar(m.f);
    m.c.motivoId.set('mo-1');
    await asentar(m.f);
    (m.el.querySelector('[data-registrar]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(REEMBOLSOS); // sin referencia no se envía
    expect(m.el.textContent).toContain('Escriba la referencia del reembolso');
    escribir(campoPorEtiqueta(m.el, 'Referencia del reembolso con Tarjeta'), 'REF-77');
    await asentar(m.f);
    (m.el.querySelector('[data-registrar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const b = m.ctl.expectOne(REEMBOLSOS).request.body as {
      reembolsos: Record<string, unknown>[];
    };
    expect(b.reembolsos.map((x) => [x['compensaAPagoId'], x['importe'], x['referencia']])).toEqual([
      ['pg-1', 100, undefined],
      ['pg-2', 17.5, 'REF-77'],
    ]);
    expect(new Set(b.reembolsos.map((x) => x['pagoId'])).size).toBe(2);
  });

  it('criterio 3 (BR-VEN-013): no deja devolver más de lo que queda y no pide cálculo', async () => {
    const m = await devolucion();
    // Reloj controlado desde antes de escribir: un cálculo programado (pausa de 250 ms) quedaría en este reloj.
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      escribir(m.el.querySelector('[data-devolver]'), '2');
      m.f.detectChanges();
      // Ausencia: primero la señal positiva (el mensaje), luego se deja pasar la pausa y se afirma que no hubo cálculo.
      expect(m.el.querySelector('[data-error-cantidad]')?.textContent).toContain('Solo queda 1');
      await vi.advanceTimersByTimeAsync(400);
      m.ctl.expectNone(CALCULAR);
    } finally {
      vi.useRealTimers();
    }
    await asentar(m.f);
    escribir(m.el.querySelector('[data-devolver]'), '1,5');
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-cantidad]')?.textContent).toContain('punto decimal');
  });

  it('criterio 3: si otra caja devolvió antes, el servidor dice qué queda y la pantalla lo muestra', async () => {
    const m = await devolucion();
    let recargo = 0;
    m.f.componentInstance.recargar.subscribe(() => recargo++);
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await asentar(m.f);
    (await vi.waitFor(() => m.ctl.expectOne(CALCULAR))).flush(
      {
        codigo: 'BR-VEN-013',
        lineas: [{ lineaId: 'l-1', vendida: 3, devuelta: 3, devolvible: 0 }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-topes]')?.textContent).toContain('no queda nada');
    expect(recargo).toBe(1);
  });

  it('sin motivos configurados lo dice y no deja registrar', async () => {
    const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } });
    await conSesion(ctl, permisos('ven.devolucion.registrar'));
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((el.querySelector('[data-registrar]') as HTMLButtonElement).disabled).toBe(true);
  });
});

describe('Reparto del reembolso (IT-042, criterio 4)', () => {
  const pago = (pagoId: string, reembolsable: number) => ({
    pagoId,
    formaPagoId: 'f',
    descripcion: pagoId,
    importe: reembolsable,
    cambio: 0,
    reembolsado: 0,
    reembolsable,
  });
  let n = 0;
  const id = () => `id-${++n}`;

  it('reparte en el orden de cobro y hasta lo reembolsable de cada pago', () => {
    const p = repartirReembolso([pago('a', 100), pago('b', 50.1)], 120.2, id);
    expect(p.renglones.map((r) => [r.compensaAPagoId, r.importe])).toEqual([
      ['a', 100],
      ['b', 20.2],
    ]);
    expect(p.faltante).toBe(0);
  });

  it('lo que no alcanza queda como faltante y no se inventa', () => {
    const p = repartirReembolso([pago('a', 10)], 10.3, id);
    expect(p.faltante).toBe(0.3);
  });

  it('devolver por partes hasta completar cuadra al centavo con lo cobrado', () => {
    // 306.24 cobrado; el servidor simulado devuelve 0.1 + 0.2 y luego el resto.
    let reembolsable = 306.24;
    let total = 0;
    for (const parte of [0.1, 0.2, 305.94]) {
      const p = repartirReembolso([pago('a', reembolsable)], parte, id);
      const sale = p.renglones.reduce((s, r) => Math.round((s + r.importe) * 100) / 100, 0);
      total = Math.round((total + sale) * 100) / 100;
      reembolsable = Math.round((reembolsable - sale) * 100) / 100;
    }
    expect(total).toBe(306.24);
    expect(reembolsable).toBe(0);
  });
});

describe('Acciones del detalle de un documento (IT-042)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(p: string[], extra: object = {}, devoluciones = true) {
    const ctl = configurar([], { banderas: { venPos: true, devoluciones } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    ctl
      .expectOne(`${VEN}/documentos?pagina=1&tamano=50`)
      .flush(
        pagina([
          { ...DOC, saldoPorPagar: 0, aCredito: false, creadoEn: '2026-12-02T09:30:00-06:00' },
        ]),
      );
    await asentar(f);
    boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush({
      ...DOC,
      lineas: [{ ...DOC.lineas[0], descuento: { tipo: 'ninguno' }, unidad: { clave: 'PZA' } }],
      subtotal: 0,
      impuestos: 0,
      ...extra,
    });
    await asentar(f);
  }

  it('con permisos ofrece devolver y cancelar', async () => {
    await abrir(['rep.ventas.consultar', 'ven.devolucion.registrar', 'ven.venta.cancelar']);
    expect(capa().querySelector('[data-devolver]')).not.toBeNull();
    expect(capa().querySelector('[data-cancelar]')).not.toBeNull();
  });

  it('IT-049: con solo venPos (devoluciones apagada) no hay botón de devolver ni de cancelar, aunque haya permiso', async () => {
    await abrir(
      ['rep.ventas.consultar', 'ven.devolucion.registrar', 'ven.venta.cancelar'],
      {},
      false,
    );
    expect(capa().querySelector('[data-devolver]')).toBeNull();
    expect(capa().querySelector('[data-cancelar]')).toBeNull();
  });

  it('sin permiso, ninguna de las dos acciones aparece', async () => {
    await abrir(['rep.ventas.consultar']);
    expect(capa().querySelector('[data-devolver]')).toBeNull();
    expect(capa().querySelector('[data-cancelar]')).toBeNull();
  });

  it('IT-054: el servidor manda devuelto en ceros en toda venta sin devoluciones: sí se cancela (respuesta real)', async () => {
    await abrir(['rep.ventas.consultar', 'ven.devolucion.registrar', 'ven.venta.cancelar'], {
      devuelto: { importe: 0, total: false },
    });
    expect(capa().querySelector('[data-cancelar]')).not.toBeNull();
    expect(capa().querySelector('[data-devolver]')).not.toBeNull();
  });

  it('BR-VEN-009: una venta con devoluciones parciales tampoco se cancela', async () => {
    await abrir(['rep.ventas.consultar', 'ven.devolucion.registrar', 'ven.venta.cancelar'], {
      devuelto: { importe: 116, total: false },
    });
    expect(capa().querySelector('[data-devolver]')).not.toBeNull();
    expect(capa().querySelector('[data-cancelar]')).toBeNull();
  });

  it('BR-VEN-009: una venta con devoluciones no se cancela, y una devuelta por completo ya no se devuelve', async () => {
    await abrir(['rep.ventas.consultar', 'ven.devolucion.registrar', 'ven.venta.cancelar'], {
      devuelto: { importe: 306.24, total: true },
    });
    expect(capa().querySelector('[data-devolver]')).toBeNull();
    expect(capa().querySelector('[data-cancelar]')).toBeNull();
  });
});
