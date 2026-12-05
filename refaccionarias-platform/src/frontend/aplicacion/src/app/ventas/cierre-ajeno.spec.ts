import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMA_EFECTIVO, FORMA_TARJETA, FORMAS_URL, POS } from '../../pruebas/ven';

import { Turnos } from './turnos';

/** Un turno abierto de otra persona, con la forma que devuelve `GET /pos/turnos` (TurnoDto). */
const AJENO = {
  id: 't-7',
  caja: { id: 'cj-2', clave: 'C2', nombre: 'Caja dos' },
  cajero: { id: 'u-7', nombre: 'Cajero de prueba' },
  estado: 'abierto',
  abiertoEn: '2026-12-02T09:00:00-06:00',
  fondoInicial: 500,
  reaperturas: 0,
  deDiaAnterior: true,
  resumen: { cobros: 3, pendientesCapturados: 0 },
  version: 4,
};
const PROPIO = { ...AJENO, id: 't-1', cajero: { id: 'u1', nombre: 'Supervisora de prueba' } };
const CORTAR = ['pos.turno.abrir', 'pos.corte.realizar', 'pos.corte.autorizar_diferencia'];
/** Respuesta 201 del corte de un turno ajeno, con la forma de `RespuestaDeCorteDto` (`corte.motivo` y `realizadoPor`). */
const CORTE_AJENO = {
  corte: {
    id: 'ct-1',
    tipo: 'corte',
    estado: 'vigente',
    declarado: [{ formaPagoId: 'EFE', importe: 900 }],
    esperado: [{ formaPagoId: 'EFE', importe: 900 }],
    diferencia: [{ formaPagoId: 'EFE', importe: 0 }],
    diferenciaTotal: 0,
    tolerancia: 0,
    realizadoPor: { id: 'u1', nombre: 'Supervisora de prueba' },
    realizadoEn: '2026-12-03T08:00:00-06:00',
    declaraciones: 1,
    motivo: 'El cajero no regresó',
  },
  turno: { ...AJENO, estado: 'cerrado', cerradoEn: '2026-12-03T08:00:00-06:00', version: 5 },
  advertencias: [],
};

/** IT-348 (diseno-interfaz.md §5): «Tarjeta» queda vacía; se nombra, nada sale antes de aceptar y se acepta. */
async function aceptarTarjetaVacia(
  m: { f: Parameters<typeof asentar>[0]; ctl: ReturnType<typeof configurar> },
  url: string,
) {
  m.ctl.expectNone(url);
  const aviso = document.querySelector('app-confirmacion [data-mensaje]')?.textContent ?? '';
  expect(aviso).toContain('Tarjeta');
  expect(aviso).not.toContain('Efectivo');
  (document.querySelector('app-confirmacion button[type="submit"]') as HTMLButtonElement).click();
  await asentar(m.f);
}

describe('Corte de un turno ajeno por el supervisor (IT-049, DEC-149)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = CORTAR, filas: object[] = [AJENO, PROPIO]) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Turnos);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos?pagina=1&tamano=50`).flush(pagina(filas));
    ctl.expectOne(`${POS}/turnos/actual`).flush(PROPIO);
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  async function abrirCorte(m: Awaited<ReturnType<typeof montar>>) {
    boton(m.el, 'Cerrar el turno de Cajero de prueba')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([FORMA_EFECTIVO, FORMA_TARJETA], 200));
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '900');
    await asentar(m.f);
  }
  const enviar = async (m: Awaited<ReturnType<typeof montar>>) => {
    (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
    await asentar(m.f);
  };

  it('DEC-149: el supervisor ve «Cerrar turno» en el turno de otra persona y no en el suyo', async () => {
    const m = await montar();
    expect(boton(m.el, 'Cerrar el turno de Cajero de prueba')).not.toBeNull();
    expect(boton(m.el, 'Cerrar el turno de Supervisora de prueba')).toBeNull();
  });

  it('sin pos.corte.autorizar_diferencia o sin pos.corte.realizar no hay acción', async () => {
    const a = await montar(['pos.turno.abrir', 'pos.corte.realizar']);
    expect(boton(a.el, 'Cerrar el turno de')).toBeNull();
    TestBed.resetTestingModule();
    const b = await montar(['pos.turno.abrir', 'pos.corte.autorizar_diferencia']);
    expect(boton(b.el, 'Cerrar el turno de')).toBeNull();
  });

  it('el motivo es obligatorio: sin él no sale la petición', async () => {
    const m = await montar();
    await abrirCorte(m);
    await enviar(m);
    m.ctl.expectNone(`${POS}/turnos/t-7/corte`);
    expect(capa().textContent).toContain('Escribe el motivo del corte.');
  });

  it('manda motivo con el turno ajeno y muestra quién cortó, el cajero y el motivo', async () => {
    const m = await montar();
    await abrirCorte(m);
    escribir(campoPorEtiqueta(capa(), 'Motivo del corte'), 'El cajero no regresó');
    await asentar(m.f);
    await enviar(m);
    await aceptarTarjetaVacia(m, `${POS}/turnos/t-7/corte`);
    const q = m.ctl.expectOne(`${POS}/turnos/t-7/corte`);
    expect(q.request.body).toMatchObject({ motivo: 'El cajero no regresó', version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(CORTE_AJENO, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    const t = capa().querySelector('[data-corte-ajeno]')?.textContent ?? '';
    expect(t).toContain('Turno de Cajero de prueba');
    expect(t).toContain('Lo cerró Supervisora de prueba');
    expect(t).toContain('El cajero no regresó');
    m.ctl.match(() => true);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('422 pos.turno.motivo_requerido se explica en palabras del corte, no de la reapertura', async () => {
    const m = await montar();
    await abrirCorte(m);
    escribir(campoPorEtiqueta(capa(), 'Motivo del corte'), 'x');
    await asentar(m.f);
    await enviar(m);
    await aceptarTarjetaVacia(m, `${POS}/turnos/t-7/corte`);
    m.ctl
      .expectOne(`${POS}/turnos/t-7/corte`)
      .flush({ codigo: 'pos.turno.motivo_requerido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    const e = capa().querySelector('[data-error-corte]')?.textContent ?? '';
    expect(e).toContain('motivo del corte');
    expect(e).not.toContain('reapertura');
  });

  it('404 al cortar un turno ajeno significa que no está a su alcance', async () => {
    const m = await montar();
    await abrirCorte(m);
    escribir(campoPorEtiqueta(capa(), 'Motivo del corte'), 'x');
    await asentar(m.f);
    await enviar(m);
    await aceptarTarjetaVacia(m, `${POS}/turnos/t-7/corte`);
    m.ctl
      .expectOne(`${POS}/turnos/t-7/corte`)
      .flush({ codigo: 'core.recurso.no_encontrado' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(capa().querySelector('[data-error-corte]')?.textContent).toContain('a tu alcance');
  });

  it('el reintento tras un corte de red usa el mismo corteId y la misma clave', async () => {
    const m = await montar();
    await abrirCorte(m);
    escribir(campoPorEtiqueta(capa(), 'Motivo del corte'), 'Se fue la luz');
    await asentar(m.f);
    await enviar(m);
    await aceptarTarjetaVacia(m, `${POS}/turnos/t-7/corte`);
    const q1 = m.ctl.expectOne(`${POS}/turnos/t-7/corte`);
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    // IT-244 H3: se pregunta cómo quedó el turno; sigue abierto y se puede repetir.
    m.ctl.expectOne(`${POS}/turnos/t-7`).flush(AJENO);
    await asentar(m.f);
    await enviar(m);
    await aceptarTarjetaVacia(m, `${POS}/turnos/t-7/corte`);
    const q2 = m.ctl.expectOne(`${POS}/turnos/t-7/corte`);
    expect(q2.request.body.corteId).toBe(q1.request.body.corteId);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.flush(CORTE_AJENO, { status: 201, statusText: 'Created' });
  });
});
