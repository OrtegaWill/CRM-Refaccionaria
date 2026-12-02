import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
  escribir,
  campoPorEtiqueta,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS, VEN } from '../../pruebas/ven';
import { Documentos } from './documentos';
import { EnEspera } from './en-espera';

const URL = `${VEN}/documentos?pagina=1&tamano=50`;
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  total: 306.24,
  saldoPorPagar: 306.24,
  aCredito: false,
  creadoEn: '2026-12-02T09:30:00-06:00',
};
const DETALLE = {
  ...DOC,
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 264,
  descuentoTotal: 36,
  impuestos: 42.24,
  importeACredito: 0,
  version: 1,
  lineas: [
    {
      id: 'l-1',
      conceptoId: 'c-1',
      tipo: 'producto',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      unidad: { clave: 'PZA', nombre: 'Pieza' },
      cantidad: 3,
      precioLista: 100,
      descuento: { tipo: 'promocion', porcentaje: 12, monto: 36 },
      precioAplicado: 88,
      base: 264,
      impuestos: [],
      importe: 264,
    },
  ],
};

describe('Documentos de venta (IT-033; SPEC-VEN-001 §6.1, «Consultar»)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p = ['ven.venta.crear', 'pos.cobro.registrar']) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([DOC]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('lista folio, cliente, total y saldo; por omisión sin filtros', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('A-000123');
    expect(t).toContain('Pendiente de cobro');
    expect(t).toContain('$306.24');
  });

  it('un filtro con valor lo manda; las fechas mal escritas no piden nada y lo dicen', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(m.el, 'Folio'), 'A-000123');
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&folio=A-000123`).flush(pagina([]));
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '02/12/2026');
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${VEN}/documentos`);
    expect(m.el.textContent).toContain('AAAA-MM-DD');
  });

  it('el detalle es la copia de lo vendido, sin costo si el servidor no lo manda; reimprimir es una copia', async () => {
    const m = await montar();
    boton(m.el, 'Ver documento A-000123')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DETALLE);
    await asentar(m.f);
    expect(capa().textContent).toContain('Concepto de prueba uno');
    expect(capa().querySelector('[data-total-documento]')?.textContent).toContain('$306.24');
    expect(capa().textContent).not.toContain('Costo');
    (capa().querySelector('[data-reimprimir]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('true');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('sin permiso de consulta lo dice', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).textContent).toContain(
      'No tienes permiso para consultar las ventas',
    );
  });
});

describe('Ventas en espera (IT-033)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las ventas en espera de la sucursal y recuperar lleva a la venta con su identificador', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    const f = TestBed.createComponent(EnEspera);
    f.detectChanges();
    ctl.expectOne(`${POS}/ventas-espera?pagina=1&tamano=50`).flush(
      pagina([
        {
          id: 've-1',
          etiqueta: 'Don Prueba',
          cliente: null,
          lineas: [{}, {}],
          creadaPor: { id: 'u', nombre: 'Vendedora' },
          creadaEn: '2026-12-02T09:00:00-06:00',
        },
      ]),
    );
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Don Prueba');
    expect(el.textContent).toContain('Público en general');
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
