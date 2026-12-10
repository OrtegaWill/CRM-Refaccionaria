import { TestBed } from '@angular/core/testing';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, configurar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { VEN } from '../../pruebas/ven';
import { DevolucionDetalle } from './devolucion-detalle';

const URL = `${VEN}/devoluciones/dv-1`;
const tick = () => new Promise((r) => setTimeout(r));
async function vueltas(f: Parameters<typeof asentar>[0]) {
  for (let i = 0; i < 4; i++) {
    await asentar(f);
    await tick();
  }
}
const DETALLE = {
  id: 'dv-1',
  folio: 'DV-000017',
  documentoId: 'do-1',
  documentoFolio: 'V-000102',
  estado: 'registrada',
  importeDevolucion: 1160.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 1160.5,
    aPagosDeCaja: 1160.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  resolucion: 'saldoFavor',
  saldoFavor: { id: 'sf-1', importe: 1160.5 },
  lineas: [
    {
      lineaId: 'li-1',
      descripcion: 'Filtro de aceite',
      cantidad: 2,
      importe: 1160.5,
      destino: 'noVendible',
      costoUnitario: 417.63,
    },
  ],
  autorizaciones: ['au-1'],
  registradoPor: { id: 'us-1', nombre: 'Persona de prueba' },
  devueltoTotal: true,
  version: 1,
  creadoEn: '2026-12-08T10:00:00-06:00',
};

async function abrir(concedidos: string[]) {
  const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } }, [
    { provide: DATOS_SUPERPOSICION, useValue: { id: 'dv-1' } },
    {
      provide: RefSuperposicion,
      useValue: { cerrar: () => undefined, intentarCerrar: () => undefined },
    },
  ]);
  await conSesion(ctl, permisos(...concedidos));
  const f = TestBed.createComponent(DevolucionDetalle);
  f.detectChanges();
  return { ctl, f, el: f.nativeElement as HTMLElement };
}

describe('Devolución de venta: detalle (IT-477; SPEC-VEN-003 §5.1; AC-VEN-08)', () => {
  afterEach(limpiar);

  it('AC-VEN-08: pide GET /ven/devoluciones/{id} y muestra importes, resolución, destino, autorización y registrador', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    const q = ctl.expectOne(URL);
    expect(q.request.method).toBe('GET');
    q.flush(DETALLE);
    await vueltas(f);
    const t = (el.textContent ?? '').replace(/\s+/g, ' ');
    expect(t).toContain('DV-000017');
    expect(t).toContain('V-000102');
    expect(t).toContain('Saldo a favor');
    expect(t).toContain('1,160.50');
    expect(t).toContain('No vendible');
    expect(t).toContain('Autorizaciones: au-1');
    expect(t).toContain('Persona de prueba');
    expect(await violacionesAxe(el)).toEqual([]);
    ctl.match(() => true);
  });

  it('IT-506 (SPEC-VEN-003 §5.1): la línea muestra su descripción y no el identificador', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    ctl.expectOne(URL).flush(DETALLE);
    await vueltas(f);
    const filas = el.querySelectorAll('[data-lineas-devolucion] tbody tr');
    expect(filas.length).toBe(1);
    expect(filas[0].textContent).toContain('Filtro de aceite');
    expect(filas[0].textContent).not.toContain('li-1');
    ctl.match(() => true);
  });

  it('DEC-256 (3), BR-CORE-003: no hay columna de costo ni con cat.costo.consultar', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar', 'cat.costo.consultar']);
    ctl.expectOne(URL).flush(DETALLE);
    await vueltas(f);
    expect(el.textContent).not.toContain('Costo unitario');
    expect(el.textContent).not.toContain('417.63');
    ctl.match(() => true);
  });

  it('un 404 se dice y Reintentar vuelve a pedir', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    ctl.expectOne(URL).flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await vueltas(f);
    expect(el.querySelector('[data-error-devolucion]')).not.toBeNull();
    (el.querySelector('[data-reintentar-devolucion]') as HTMLButtonElement).click();
    await vueltas(f);
    ctl.expectOne(URL).flush(DETALLE);
    await vueltas(f);
    expect(el.querySelector('[data-error-devolucion]')).toBeNull();
    ctl.match(() => true);
  });
});
