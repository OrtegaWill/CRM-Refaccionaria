import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  contieneTexto,
  componenteDe,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  FORMA_EFECTIVO,
  FORMA_TARJETA,
  FORMAS_URL,
  MOTIVOS_URL,
  POS,
  TURNO_ABIERTO,
  PERMISOS_DE_CAJA,
} from '../../pruebas/ven';
import { anotarCobro } from '@nucleo/pos';
import { anotarOperacionDeDinero } from '@nucleo/ventas/diario-de-dinero';
import { SuperposicionServicio } from '@ui';
import { TurnoActual } from './turno-actual';

const ESPERADO = 1234.56;
const CON_ESPERADO = {
  ...TURNO_ABIERTO,
  resumen: { ...TURNO_ABIERTO.resumen, esperado: [{ formaPagoId: 'EFE', importe: ESPERADO }] },
};

/** El cajero de la prueba autoriza retiros (DEC-234): las pruebas de movimientos retiran por omisión. */
const CAJA_CON_RETIROS = [...PERMISOS_DE_CAJA, 'pos.movimiento.autorizar_retiro'];

async function montar(p: string[] = CAJA_CON_RETIROS, turno: object | null = TURNO_ABIERTO) {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(TurnoActual);
  f.detectChanges();
  if (turno) {
    ctl.expectOne(`${POS}/turnos/actual`).flush(turno);
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
  } else {
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/cajas`)
      .flush(
        pagina([
          {
            id: 'cj-1',
            clave: 'C1',
            nombre: 'Caja de prueba',
            activa: true,
            turnoAbierto: false,
            dispositivoId: null,
            version: 1,
          },
        ]),
      );
  }
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;
const formas = (m: M) => {
  m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO, FORMA_TARJETA], 200));
};

/** IT-348 (diseno-interfaz.md §5): «Tarjeta» queda vacía; se nombra, nada sale antes de aceptar y se acepta. */
async function aceptarTarjetaVacia(m: M, url: string) {
  m.ctl.expectNone(url);
  const aviso = document.querySelector('app-confirmacion [data-mensaje]')?.textContent ?? '';
  expect(aviso).toContain('Tarjeta');
  expect(aviso).not.toContain('Efectivo');
  (document.querySelector('app-confirmacion button[type="submit"]') as HTMLButtonElement).click();
  await asentar(m.f);
}

describe('Mi turno (IT-033; SPEC-POS-001 §5.1, BR-POS-001, BR-POS-003, FR-POS-007)', () => {
  afterEach(() => {
    limpiar();
  });

  it('sin turno: elige caja y declara el fondo; manda cajaId y fondoInicial, nada de empresa, sucursal ni cajero', async () => {
    const m = await montar(CAJA_CON_RETIROS, null);
    expect(m.el.querySelector('[data-abrir-turno]')).not.toBeNull();
    await elegirOpcion(() => asentar(m.f), m.el, 'Caja', 'C1');
    escribir(campoPorEtiqueta(m.el, 'Fondo inicial'), '500');
    await asentar(m.f);
    (m.el.querySelector('[data-abrir]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/turnos`);
    expect(q.request.body).toEqual({ cajaId: 'cj-1', fondoInicial: 500 });
    q.flush(TURNO_ABIERTO);
    await asentar(m.f);
    m.ctl.match((r) => r.url.includes('/movimientos'));
    expect(m.el.querySelector('[data-turno-abierto]')).not.toBeNull();
  });

  it('diseño 2026-12: tarjeta del turno, indicadores con entradas y salidas, y movimientos en tabla', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...CAJA_CON_RETIROS));
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    const persona = { id: 'u-1', nombre: 'Persona de prueba' };
    const mov = (id: string, tipo: string, importe: number) => ({
      id,
      tipo,
      importe,
      motivo: { id: 'mo-1', descripcion: `Motivo ${id}` },
      creadoPor: persona,
      creadoEn: '2026-12-23T10:00:00-06:00',
    });
    ctl
      .expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`)
      .flush(pagina([mov('a', 'entrada', 200), mov('b', 'salida', 150), mov('c', 'retiro', 1000)]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('.tarjeta-turno')?.textContent).toContain('Turno abierto');
    expect(el.querySelector('[data-total-entradas]')?.textContent).toContain('$200.00');
    expect(el.querySelector('[data-total-salidas]')?.textContent).toContain('$1,150.00');
    // IT-881: la franja es la común (región con nombre) y cada cifra es un ui-indicador con su nota.
    const franja = el.querySelector('ui-indicadores section[aria-label="Resumen del turno"]');
    expect(franja?.querySelectorAll('ui-indicador').length).toBe(4);
    expect(franja?.querySelector('[data-indicador="entradas"] .nota')?.textContent).toBe(
      '1 movimientos',
    );
    expect(franja?.querySelector('[data-indicador="salidas"] .nota')?.textContent).toBe(
      '2 movimientos',
    );
    expect(el.querySelector('.indicadores-turno')).toBeNull();
    const filas = el.querySelectorAll('[data-movimientos] tbody tr');
    expect(filas.length).toBe(3);
    expect(filas[2].textContent).toContain('Retiro');
    expect(filas[2].textContent).toContain('−$1,000.00');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('H5 (dinero): con más de una página de movimientos, los totales de entradas y salidas suman todas las páginas', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...CAJA_CON_RETIROS));
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    const persona = { id: 'u-1', nombre: 'Persona de prueba' };
    const mov = (id: string, tipo: string, importe: number) => ({
      id,
      tipo,
      importe,
      motivo: { id: 'mo-1', descripcion: `Motivo ${id}` },
      creadoPor: persona,
      creadoEn: '2026-12-23T10:00:00-06:00',
    });
    // 250 movimientos: 200 en la primera página (de $1 cada entrada) y 50 en la segunda (de $2 cada salida).
    const primera = Array.from({ length: 200 }, (_, i) => mov(`e${i}`, 'entrada', 1));
    const segunda = Array.from({ length: 50 }, (_, i) => mov(`s${i}`, 'salida', 2));
    ctl
      .expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos` && r.params.get('pagina') === '1')
      .flush({ datos: primera, pagina: 1, tamano: 200, total: 250 });
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos` && r.params.get('pagina') === '2')
      .flush({ datos: segunda, pagina: 2, tamano: 200, total: 250 });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-total-entradas]')?.textContent).toContain('$200.00');
    expect(el.querySelector('[data-total-salidas]')?.textContent).toContain('$100.00');
    expect(el.querySelectorAll('[data-movimientos] tbody tr').length).toBe(250);
  });

  it('el fondo con coma no se acepta', async () => {
    const m = await montar(CAJA_CON_RETIROS, null);
    await elegirOpcion(() => asentar(m.f), m.el, 'Caja', 'C1');
    escribir(campoPorEtiqueta(m.el, 'Fondo inicial'), '1,5');
    await asentar(m.f);
    (m.el.querySelector('[data-abrir]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/turnos`);
    expect(m.el.textContent).toContain('punto decimal');
  });

  it('criterio 7: sin cajas configuradas lo dice y no deja abrir', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...CAJA_CON_RETIROS));
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/cajas`).flush(pagina([]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-sin-cajas]')?.textContent).toContain(
      'Todavía no hay cajas configuradas',
    );
    expect((el.querySelector('[data-abrir]') as HTMLButtonElement).disabled).toBe(true);
  });

  describe('criterio 5: corte a ciegas', () => {
    it('aunque el servidor mande lo esperado con el turno abierto, no está en la pantalla ni en la memoria', async () => {
      const m = await montar(CAJA_CON_RETIROS, CON_ESPERADO);
      expect(m.el.textContent).not.toContain('1,234.56');
      expect(m.el.textContent).not.toContain('1234.56');
      expect(
        contieneTexto(componenteDe(m.el.parentElement?.firstElementChild ?? m.el), '1234.56'),
      ).toBe(false);
      expect(
        JSON.stringify((m.f.componentInstance as unknown as { turno(): unknown }).turno()),
      ).not.toContain('1234.56');
      // Solo conteos.
      expect(m.el.querySelector('[data-cobros]')?.textContent).toContain('3');
    });

    it('el arqueo es a ciegas: la respuesta con esperado y diferencia no llega a la pantalla', async () => {
      const m = await montar();
      boton(m.el, 'Arqueo')?.click();
      await asentar(m.f);
      formas(m);
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
      await asentar(m.f);
      (capa().querySelector('[data-guardar-arqueo]') as HTMLButtonElement).click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${POS}/turnos/t-1/arqueo`);
      expect(q.request.body).toEqual({
        arqueoId: expect.any(String),
        declarado: [
          { formaPagoId: 'EFE', importe: 10 },
          { formaPagoId: 'TAR', importe: 0 },
        ],
      });
      q.flush({
        id: 'aq-1',
        tipo: 'arqueo',
        declaradoEn: '2026-12-02T10:00:00-06:00',
        declarado: [],
        esperado: [{ formaPagoId: 'EFE', importe: ESPERADO }],
        diferencia: [{ formaPagoId: 'EFE', importe: -1224.56 }],
      });
      await asentar(m.f);
      expect(capa().textContent).toContain('Arqueo registrado');
      expect(capa().textContent).not.toMatch(/1,?234\.56|1,?224\.56/);
      expect(contieneTexto(m.f.componentInstance as object, '1224.56')).toBe(false);
    });

    it('al cerrar, la respuesta del corte trae lo esperado y recién entonces se muestra, con la advertencia de pendientes', async () => {
      const m = await montar();
      boton(m.el, 'Cerrar turno')?.click();
      await asentar(m.f);
      formas(m);
      await asentar(m.f);
      expect(capa().textContent).not.toContain('1,234.56');
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '1234.56');
      await asentar(m.f);
      (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
      await asentar(m.f);
      await aceptarTarjetaVacia(m, `${POS}/turnos/t-1/corte`);
      const q = m.ctl.expectOne(`${POS}/turnos/t-1/corte`);
      expect(q.request.body).toMatchObject({
        declarado: [
          { formaPagoId: 'EFE', importe: 1234.56 },
          { formaPagoId: 'TAR', importe: 0 },
        ],
        version: 2,
      });
      expect(q.request.body.corteId).toBeTruthy();
      q.flush({
        corte: {
          id: 'ct-1',
          tipo: 'corte',
          estado: 'vigente',
          declarado: [
            { formaPagoId: 'EFE', importe: 1234.56 },
            { formaPagoId: 'TAR', importe: 0 },
          ],
          esperado: [
            { formaPagoId: 'EFE', importe: 1234.56 },
            { formaPagoId: 'TAR', importe: 0 },
          ],
          diferencia: [
            { formaPagoId: 'EFE', importe: 0 },
            { formaPagoId: 'TAR', importe: 0 },
          ],
          diferenciaTotal: 0,
          tolerancia: 0,
          realizadoPor: { id: 'u', nombre: 'n' },
          realizadoEn: '2026-12-02T18:00:00-06:00',
          declaraciones: 1,
        },
        turno: { ...TURNO_ABIERTO, estado: 'cerrado' },
        advertencias: [{ codigo: 'pos.corte.pendientes_de_cobro', cantidad: 2 }],
      });
      await asentar(m.f);
      expect(capa().querySelector('[data-corte-cerrado]')).not.toBeNull();
      expect(capa().textContent).toContain('$1,234.56');
      expect(capa().querySelector('[data-advertencia-corte]')?.textContent).toContain(
        '2 documentos pendientes',
      );
    });

    it('IT-340 F2 (SPEC-POS-001): tras el corte registrado, Esc cierra sin preguntar por captura y se relee el turno', async () => {
      const m = await montar();
      boton(m.el, 'Cerrar turno')?.click();
      await asentar(m.f);
      formas(m);
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
      await asentar(m.f);
      (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
      await asentar(m.f);
      await aceptarTarjetaVacia(m, `${POS}/turnos/t-1/corte`);
      m.ctl.expectOne(`${POS}/turnos/t-1/corte`).flush({
        corte: {
          id: 'ct-1',
          declarado: [{ formaPagoId: 'EFE', importe: 10 }],
          esperado: [{ formaPagoId: 'EFE', importe: 10 }],
          diferencia: [{ formaPagoId: 'EFE', importe: 0 }],
          realizadoPor: { id: 'u', nombre: 'n' },
        },
        turno: { ...TURNO_ABIERTO, estado: 'cerrado' },
        advertencias: [],
      });
      await asentar(m.f);
      document.activeElement?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(m.f);
      expect(document.body.textContent).not.toContain('Captura sin guardar');
      expect(document.querySelector('[data-corte-cerrado]')).toBeNull();
      m.ctl.expectOne(`${POS}/turnos/actual`);
    });

    it('una diferencia fuera de tolerancia queda pendiente de supervisor: se dice y se repite con el mismo corteId', async () => {
      const m = await montar();
      boton(m.el, 'Cerrar turno')?.click();
      await asentar(m.f);
      formas(m);
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
      await asentar(m.f);
      (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
      await asentar(m.f);
      await aceptarTarjetaVacia(m, `${POS}/turnos/t-1/corte`);
      const q1 = m.ctl.expectOne(`${POS}/turnos/t-1/corte`);
      q1.flush(
        {
          tipo: 'requiere-autorizacion',
          solicitudId: 's',
          accion: 'pos.corte.autorizar_diferencia',
          motivoRequerido: true,
          valorSolicitado: 5,
          unidad: 'importe',
          limiteUsuario: 0,
        },
        { status: 428, statusText: 'x' },
      );
      await asentar(m.f);
      expect(capa().querySelector('[data-corte-pendiente]')).not.toBeNull();
      (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
      await asentar(m.f);
      await aceptarTarjetaVacia(m, `${POS}/turnos/t-1/corte`);
      const q2 = m.ctl.expectOne(`${POS}/turnos/t-1/corte`);
      expect(q2.request.body.corteId).toBe(q1.request.body.corteId);
      q2.flush({}, { status: 500, statusText: 'x' });
    });
  });

  it('movimiento: sin motivos configurados lo dice; con motivo manda movimientoId, tipo, importe y motivoId', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(
        pagina(
          [
            {
              id: 'mo-1',
              clave: 'M1',
              descripcion: 'Motivo de prueba',
              activo: true,
              tipo: 'movimientoCaja',
            },
          ],
          200,
        ),
      );
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Importe'), '200');
    await elegirOpcion(() => asentar(m.f), capa(), 'Motivo', 'Motivo de prueba');
    (capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/turnos/t-1/movimientos`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      movimientoId: expect.any(String),
      tipo: 'retiro',
      importe: 200,
      motivoId: 'mo-1',
    });
    q.flush({ id: 'mv-1' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().querySelector('[data-error-movimiento]')).not.toBeNull();
  });

  for (const [tipo, hay, noHay] of [
    ['anticipo', '[data-ir-anticipos]', '[data-ir-venta]'],
    ['venta', '[data-ir-venta]', '[data-ir-anticipos]'],
  ] as const) {
    it(`BR-VEN-012: con un cobro de ${tipo} sin confirmar no hay corte y el aviso lleva a donde se resuelve`, async () => {
      localStorage.clear();
      const m = await montar();
      anotarCobro({ usuarioId: 'ana', tipo, clave: 'k-1', documentoId: 'd-1', pagoIds: ['pg-1'] });
      (m.el.querySelector('[data-corte]') as HTMLButtonElement).click();
      await asentar(m.f);
      const aviso = m.el.querySelector('[data-corte-bloqueado]') as HTMLElement;
      expect(aviso.querySelector(hay)).not.toBeNull();
      expect(aviso.querySelector(noHay)).toBeNull();
      expect(aviso.querySelector('a')?.getAttribute('href') ?? null).toEqual(
        tipo === 'anticipo' ? expect.stringContaining('anticipos') : null,
      );
      expect(capa()?.textContent ?? '').not.toContain('Cerrar turno');
      localStorage.clear();
    });
  }

  it('BR-VEN-012: con una devolución de anticipo sin confirmar no hay corte', async () => {
    localStorage.clear();
    const m = await montar();
    anotarOperacionDeDinero({
      usuarioId: 'ana',
      tipo: 'devolucionAnticipo',
      clave: 'k-1',
      operacionId: 'op-1',
      documentoId: 'an-1',
      pagoIds: [],
    });
    (m.el.querySelector('[data-corte]') as HTMLButtonElement).click();
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-corte-bloqueado]') as HTMLElement;
    expect(aviso.querySelector('[data-ir-devolucion-anticipo]')).not.toBeNull();
    expect(aviso.querySelector('[data-ir-venta]')).toBeNull();
    expect(capa()?.textContent ?? '').not.toContain('Cerrar turno');
    localStorage.clear();
  });

  it('un turno de un día anterior lo dice', async () => {
    const m = await montar(CAJA_CON_RETIROS, { ...TURNO_ABIERTO, deDiaAnterior: true });
    expect(m.el.querySelector('[data-dia-anterior]')?.textContent).toContain('día anterior');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());

// ---- IT-156, H1: el movimiento de caja sin respuesta queda congelado y en el diario ----
describe('Movimiento de caja sin respuesta (IT-156 H1; SPEC-POS-001 §5.1, L27)', () => {
  const MOV = `${POS}/turnos/t-1/movimientos`;
  afterEach(() => {
    limpiar();
    localStorage.removeItem('pos.diario-de-movimientos');
  });

  async function enviarRetiro(m: M) {
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    for (const q of m.ctl.match((r) => r.url === MOTIVOS_URL))
      q.flush(
        pagina(
          [
            {
              id: 'mo-1',
              clave: 'M1',
              descripcion: 'Motivo de prueba',
              activo: true,
              tipo: 'movimientoCaja',
            },
          ],
          200,
        ),
      );
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Importe'), '500');
    await elegirOpcion(() => asentar(m.f), capa(), 'Motivo', 'Motivo de prueba');
    (capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === MOV && r.method === 'POST');
    const envio = { cuerpo: q.request.body, clave: q.request.headers.get('Idempotency-Key') };
    q.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    return envio;
  }

  it('H1: sin respuesta se congela; el reintento lleva el mismo movimientoId, cuerpo y clave aunque se edite el importe', async () => {
    const m = await montar();
    const primero = await enviarRetiro(m);
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    escribir(campoPorEtiqueta(capa(), 'Importe'), '900');
    await asentar(m.f);
    (capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === MOV && r.method === 'POST');
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === MOV && r.method === 'POST');
    expect(q.request.body).toEqual(primero.cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(primero.clave);
    expect(q.request.body.importe).toBe(500);
    // El diario guarda solo identificadores. Se compara campo por campo: un identificador aleatorio puede contener «500».
    const diario = JSON.parse(localStorage.getItem('pos.diario-de-movimientos') ?? '[]');
    expect(diario).toStrictEqual([
      {
        usuarioId: expect.any(String),
        clave: primero.clave,
        movimientoId: primero.cuerpo.movimientoId,
        turnoId: 't-1',
        dueno: expect.stringMatching(/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/),
        latido: expect.any(Number),
        // Primer envío (N1): lo fija la primera renovación del latido.
        enviadoEn: expect.any(Number),
      },
    ]);
  });

  it('H1, DEC-195: en el reintento, si el diario ya no se puede reescribir, se repite el mismo envío y no se dice que no se registró', async () => {
    const m = await montar();
    const primero = await enviarRetiro(m);
    const original = Storage.prototype.setItem;
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
      this: Storage,
      k: string,
      v: string,
    ) {
      if (k === 'pos.diario-de-movimientos') throw new Error('lleno');
      original.call(this, k, v);
    });
    try {
      (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
      await asentar(m.f);
      const q = m.ctl.expectOne((r) => r.url === MOV && r.method === 'POST');
      expect(q.request.body).toEqual(primero.cuerpo);
      expect(q.request.headers.get('Idempotency-Key')).toBe(primero.clave);
      q.error(new ProgressEvent('error'), { status: 0 });
      await asentar(m.f);
      expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
      expect(capa().textContent).not.toContain('No se registró el movimiento');
      expect(localStorage.getItem('pos.diario-de-movimientos')).toContain(
        primero.cuerpo.movimientoId,
      );
    } finally {
      espia.mockRestore();
    }
  });

  it('H1: cerrar y abrir otro movimiento consulta el anterior; si quedó registrado lo dice', async () => {
    const m = await montar();
    const primero = await enviarRetiro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOV && r.method === 'GET');
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOTIVOS_URL);
    m.ctl
      .expectOne((r) => r.url === MOV && r.method === 'GET')
      .flush(pagina([{ id: primero.cuerpo.movimientoId, tipo: 'retiro', importe: 500 }]));
    await asentar(m.f);
    expect(capa().querySelector('[data-ya-registrado]')).not.toBeNull();
    expect(localStorage.getItem('pos.diario-de-movimientos')).toBeNull();
  });

  // IT-267: un turno con más de 200 movimientos; la consulta lee todas las páginas antes de sondear.
  const otros = (n: number) =>
    Array.from({ length: n }, (_, i) => ({ id: `mv-otro-${i}`, tipo: 'retiro', importe: 7 }));
  const paginaDe = (datos: object[], numero: number, total: number) => ({
    datos,
    pagina: numero,
    tamano: 200,
    total,
  });

  async function reabrirConPagina1(m: M, total: number) {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOV && r.method === 'GET');
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOTIVOS_URL);
    const q1 = m.ctl.expectOne((r) => r.url === MOV && r.method === 'GET');
    expect(q1.request.params.get('pagina')).toBe('1');
    q1.flush(paginaDe(otros(200), 1, total));
    await asentar(m.f);
  }

  it('IT-267: con más de 200 movimientos, la página 2 trae el anterior: quedó registrado y no se sondea', async () => {
    const m = await montar();
    const primero = await enviarRetiro(m);
    await reabrirConPagina1(m, 201);
    const q2 = m.ctl.expectOne((r) => r.url === MOV && r.method === 'GET');
    expect(q2.request.params.get('pagina')).toBe('2');
    q2.flush(paginaDe([{ id: primero.cuerpo.movimientoId, tipo: 'retiro', importe: 500 }], 2, 201));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === MOV && r.method === 'POST');
    expect(capa().querySelector('[data-ya-registrado]')).not.toBeNull();
    expect(localStorage.getItem('pos.diario-de-movimientos')).toBeNull();
  });

  it('IT-267: con más de 200 movimientos y sin el anterior en ninguna página, se sondea con su clave', async () => {
    const m = await montar();
    const primero = await enviarRetiro(m);
    await reabrirConPagina1(m, 201);
    m.ctl
      .expectOne((r) => r.url === MOV && r.method === 'GET' && r.params.get('pagina') === '2')
      .flush(paginaDe(otros(1), 2, 201));
    await asentar(m.f);
    const sonda = m.ctl.expectOne((r) => r.url === MOV && r.method === 'POST' && r.body === null);
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(primero.clave);
    sonda.flush(
      { codigo: 'core.peticion_mal_formada' },
      { status: 400, statusText: 'Bad Request' },
    );
    await asentar(m.f);
    expect(capa().querySelector('[data-anterior-no-registrado]')).not.toBeNull();
  });

  it('IT-267: si el total cambia entre páginas no se sabe: ni se sondea ni se da por no registrado', async () => {
    const m = await montar();
    await enviarRetiro(m);
    await reabrirConPagina1(m, 201);
    m.ctl
      .expectOne((r) => r.url === MOV && r.method === 'GET' && r.params.get('pagina') === '2')
      .flush(paginaDe(otros(2), 2, 202));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === MOV && r.method === 'POST');
    expect(capa().querySelector('[data-anterior-no-registrado]')).toBeNull();
    expect(localStorage.getItem('pos.diario-de-movimientos')).not.toBeNull();
  });

  it('H1: mientras se envía, «Cancelar» no cierra el diálogo', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    for (const q of m.ctl.match((r) => r.url === MOTIVOS_URL))
      q.flush(
        pagina(
          [
            {
              id: 'mo-1',
              clave: 'M1',
              descripcion: 'Motivo de prueba',
              activo: true,
              tipo: 'movimientoCaja',
            },
          ],
          200,
        ),
      );
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Importe'), '500');
    await elegirOpcion(() => asentar(m.f), capa(), 'Motivo', 'Motivo de prueba');
    (capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === MOV && r.method === 'POST');
    escribir(campoPorEtiqueta(capa(), 'Importe'), '');
    await asentar(m.f);
    boton(capa(), 'Cancelar')?.click();
    await asentar(m.f);
    expect(capa().querySelector('[data-guardar-movimiento]')).not.toBeNull();
    // Ni se cierra ni ofrece descartar: mientras sale no hay confirmación que aceptar.
    expect(document.body.textContent).not.toContain('Captura sin guardar');
    expect(boton(document.body, 'Salir y descartar')).toBeFalsy();
  });

  it('H1: si el anterior no quedó registrado lo dice y pide confirmar antes de capturar otro', async () => {
    const m = await montar();
    await enviarRetiro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOV && r.method === 'GET');
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOTIVOS_URL);
    m.ctl.expectOne((r) => r.url === MOV && r.method === 'GET').flush(pagina([]));
    await asentar(m.f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    m.ctl
      .expectOne((r) => r.url === MOV && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(m.f);
    expect(capa().querySelector('[data-anterior-no-registrado]')).not.toBeNull();
    const registrar = () => capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement;
    expect(registrar().disabled).toBe(true);
    (capa().querySelector('[data-confirmar-nuevo]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(registrar().disabled).toBe(false);
  });

  it.each([
    ['sin diario disponible', (k: string) => k.startsWith('pos.diario-de-movimientos')],
    // La sonda de disponibilidad sí escribe; lo que falla es anotar el envío.
    [
      'con diario disponible pero sin poder anotar',
      (k: string) => k === 'pos.diario-de-movimientos',
    ],
  ])('H1: %s no se envía y lo dice', async (_caso, falla) => {
    const m = await montar();
    const original = Storage.prototype.setItem;
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
      this: Storage,
      k: string,
      v: string,
    ) {
      if (falla(k)) throw new Error('lleno');
      original.call(this, k, v);
    });
    try {
      boton(m.el, 'Registrar movimiento')?.click();
      await asentar(m.f);
      for (const q of m.ctl.match((r) => r.url === MOTIVOS_URL))
        q.flush(
          pagina(
            [
              {
                id: 'mo-1',
                clave: 'M1',
                descripcion: 'Motivo de prueba',
                activo: true,
                tipo: 'movimientoCaja',
              },
            ],
            200,
          ),
        );
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Importe'), '500');
      await elegirOpcion(() => asentar(m.f), capa(), 'Motivo', 'Motivo de prueba');
      (capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.url === MOV && r.method === 'POST');
      expect(capa().querySelector('[data-error-movimiento]')?.textContent).toContain('diario');
    } finally {
      espia.mockRestore();
    }
  });

  it('H1: con un movimiento sin confirmar no hay corte', async () => {
    const m = await montar();
    localStorage.setItem(
      'pos.diario-de-movimientos',
      JSON.stringify([
        {
          usuarioId: 'ana',
          clave: 'k-1',
          dueno: 'otra',
          latido: Date.now(),
          movimientoId: 'mv-9',
          turnoId: 't-1',
        },
      ]),
    );
    (m.el.querySelector('[data-corte]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-corte-bloqueado] [data-ir-movimiento]')).not.toBeNull();
    expect(capa()?.textContent ?? '').not.toContain('Cerrar turno');
  });

  it('H1: si no se puede saber si el anterior quedó registrado, el nuevo no se envía', async () => {
    const m = await montar();
    await enviarRetiro(m);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOV && r.method === 'GET');
    boton(m.el, 'Registrar movimiento')?.click();
    await asentar(m.f);
    m.ctl.match((r) => r.url === MOTIVOS_URL);
    m.ctl
      .expectOne((r) => r.url === MOV && r.method === 'GET')
      .error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(capa().querySelector('[data-dudosa]')).not.toBeNull();
    expect((capa().querySelector('[data-guardar-movimiento]') as HTMLButtonElement).disabled).toBe(
      true,
    );
  });
});
