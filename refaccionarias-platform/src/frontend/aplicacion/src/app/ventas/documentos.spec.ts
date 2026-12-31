import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
import type { HttpTestingController } from '@angular/common/http/testing';
import { anotarOperacionDeDinero } from '@nucleo/ventas';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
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
import { POS, VEN, pulsar as teclear } from '../../pruebas/ven';
import { DocumentoDetalle, Documentos } from './documentos';
import { EnEspera } from './en-espera';
import { ReembolsosPorVer } from './reembolsos-por-ver';

const porVer = () => TestBed.runInInjectionContext(() => new ReembolsosPorVer());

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
    localStorage.clear();
  });

  async function montar(p = ['ven.venta.crear', 'pos.cobro.registrar']) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([DOC]));
    // Diseño 2026-12: los indicadores de arriba piden «pendientes de cobro» con tamaño 1.
    for (const r of ctl.match(
      (r) => r.url === `${VEN}/documentos` && r.params.get('tamano') === '1',
    ))
      r.flush({ ...pagina([]), tamano: 1 });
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

  it('pedido de Will: fecha a medias no marca error; fecha imposible y «Hasta» antes de «Desde» avisan y no consultan', async () => {
    const m = await montar();
    const desde = campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)');
    const hasta = campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)');
    escribir(desde, '2026-1');
    await asentar(m.f);
    expect(m.el.querySelector('ui-campo .error')).toBeNull();
    escribir(desde, '2026-02-31');
    await asentar(m.f);
    expect(m.el.textContent).toContain('Escriba una fecha real como AAAA-MM-DD');
    escribir(desde, '2026-12-20');
    escribir(hasta, '2026-12-19');
    await asentar(m.f);
    expect(m.el.textContent).toContain('«Hasta» no puede ser antes de «Desde»');
    m.ctl.expectNone((r) => r.url === `${VEN}/documentos` && r.params.get('tamano') !== '1');
    escribir(hasta, '2026-12-21');
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${VEN}/documentos` && r.params.has('hasta'));
    expect(q.request.params.get('desde')).toBe('2026-12-20');
    expect(q.request.params.get('hasta')).toBe('2026-12-21');
    q.flush(pagina([]));
  });

  it('pedido de Will: cada fecha trae un calendario que llena el campo', async () => {
    const m = await montar();
    const calendarios = m.el.querySelectorAll<HTMLInputElement>('[data-calendario]');
    expect(calendarios.length).toBe(2);
    expect(calendarios[0].type).toBe('date');
    expect(calendarios[0].getAttribute('aria-label')).toBe('Elegir desde en el calendario');
    calendarios[0].value = '2026-12-18';
    calendarios[0].dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect((campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)') as HTMLInputElement).value).toBe(
      '2026-12-18',
    );
    m.ctl
      .expectOne((r) => r.url === `${VEN}/documentos` && r.params.get('desde') === '2026-12-18')
      .flush(pagina([]));
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('diseño 2026-12: «Hoy» llena Desde y Hasta con la fecha de la sucursal; otro toque los limpia', async () => {
    const m = await montar();
    for (const r of m.ctl.match(`${API}/core/sesiones/contexto`))
      r.flush({
        empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
        sucursal: {
          id: 's-1',
          codigo: 'S1',
          nombre: 'Sucursal',
          zonaHoraria: 'America/Mexico_City',
        },
      });
    await asentar(m.f);
    const hoy = m.el.querySelector('[data-periodo="hoy"]') as HTMLButtonElement;
    expect(hoy).not.toBeNull();
    hoy.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${VEN}/documentos` && r.params.has('desde'));
    expect(q.request.params.get('desde')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(q.request.params.get('hasta')).toBe(q.request.params.get('desde'));
    q.flush(pagina([]));
    await asentar(m.f);
    expect(hoy.getAttribute('aria-pressed')).toBe('true');
    hoy.click();
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([]));
    expect((campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)') as HTMLInputElement).value).toBe('');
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

  it('IT-640 (SPEC-CAT-002 AC-V2-03): el detalle marca en texto solo la línea con precio de sucursal', async () => {
    const m = await montar();
    boton(m.el, 'Ver documento A-000123')?.click();
    await asentar(m.f);
    const linea = DETALLE.lineas[0];
    const otra = {
      ...linea,
      id: 'l-2',
      codigo: 'COD-002',
      descripcion: 'Concepto de prueba dos',
      origenPrecio: 'empresa',
    };
    m.ctl
      .expectOne(`${VEN}/documentos/doc-1`)
      .flush({ ...DETALLE, lineas: [{ ...linea, origenPrecio: 'sucursal' }, otra] });
    await asentar(m.f);
    const marcas = capa().querySelectorAll('[data-origen-precio]');
    expect(marcas.length).toBe(1);
    expect(marcas[0].textContent?.trim()).toBe('Precio de sucursal');
    expect(marcas[0].closest('tr')?.textContent).toContain('Concepto de prueba uno');
  });

  it('IT-640: sin origen de precio en el detalle no sale ninguna marca', async () => {
    const m = await montar();
    boton(m.el, 'Ver documento A-000123')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DETALLE);
    await asentar(m.f);
    expect(capa().querySelector('[data-origen-precio]')).toBeNull();
  });

  it('IT-612 (SPEC-VEN-004): el detalle muestra la unidad copiada (identificador y descripción)', async () => {
    const m = await montar();
    boton(m.el, 'Ver documento A-000123')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush({
      ...DETALLE,
      unidad: { id: 'un-9', identificador: 'ECO-09', descripcion: 'Unidad ficticia nueve' },
    });
    await asentar(m.f);
    expect(capa().querySelector('[data-unidad-documento]')?.textContent?.trim()).toBe(
      'ECO-09 · Unidad ficticia nueve',
    );
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('IT-612: un documento sin unidad no tiene renglón de unidad', async () => {
    const otra = await montar();
    boton(otra.el, 'Ver documento A-000123')?.click();
    await asentar(otra.f);
    otra.ctl.expectOne(`${VEN}/documentos/doc-1`).flush({ ...DETALLE, unidad: null });
    await asentar(otra.f);
    expect(capa().querySelector('[data-unidad-documento]')).toBeNull();
  });

  it('IT-166 (DEC-201): en el detalle, `Alt+U` factura la venta cobrada como el botón', async () => {
    const ctl = configurar([], { banderas: { venPos: true, fis: true } });
    await conSesion(
      ctl,
      permisos('ven.venta.crear', 'fis.factura.emitir', 'fis.comprobante.consultar'),
    );
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([DOC]));
    await asentar(f);
    boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-1`).flush({ ...DETALLE, saldoPorPagar: 0 });
    await asentar(f);
    ctl.expectOne(`${API}/fis/documentos/doc-1`).flush({ documentoId: 'doc-1', amparado: false });
    await asentar(f);
    teclear('u', document.activeElement ?? document, { altKey: true });
    await asentar(f);
    expect(capa().querySelectorAll('app-facturar-dialogo')).toHaveLength(1);
    ctl.expectOne(`${API}/fis/preparacion`);
  });

  describe('IT-111: reembolso de una venta ya cerrada, tras recargar', () => {
    const DIARIO = 'ven.diario-de-dinero';
    const CERRADAS = [
      ['cancelada', { estado: 'cancelado' }],
      ['devuelta por completo', { devuelto: { importe: 306.24, total: true } }],
    ] as const;

    async function abrirCerrada(cambios: object, anotada: boolean) {
      const ctl = configurar([], {
        banderas: { venPos: true, devoluciones: true, anticipos: true },
      });
      await conSesion(
        ctl,
        permisos('ven.venta.crear', 'pos.cobro.registrar', 'ven.venta.cancelar'),
      );
      if (anotada) {
        anotarOperacionDeDinero({
          usuarioId: TestBed.inject(SesionServicio).usuario()!,
          tipo: 'cancelacion',
          clave: 'clave-1',
          operacionId: 'op-perdida',
          documentoId: 'doc-1',
          pagoIds: ['pg-perdido'],
        });
      }
      const f = TestBed.createComponent(Documentos);
      f.detectChanges();
      ctl.expectOne(URL).flush(pagina([DOC]));
      await asentar(f);
      boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
      await asentar(f);
      ctl.expectOne(`${VEN}/documentos/doc-1`).flush({ ...DETALLE, saldoPorPagar: 0, ...cambios });
      await asentar(f);
      return { f, ctl };
    }
    const pulsar = (s: string) => (capa().querySelector(s) as HTMLButtonElement).click();

    for (const [nombre, cambios] of CERRADAS) {
      it(`BR-VEN-009: venta ${nombre}: abre la vista que imprime, sin cancelar, devolver ni enviar`, async () => {
        const m = await abrirCerrada(cambios, true);
        expect(capa().querySelector('[data-cancelar]')).toBeNull();
        expect(capa().querySelector('[data-devolver]')).toBeNull();
        pulsar('[data-ver-reembolso]');
        await asentar(m.f);
        const q = m.ctl.expectOne(`${POS}/pagos/pg-perdido`);
        expect(q.request.method).toBe('GET');
        q.flush({ pagoId: 'pg-perdido' });
        await asentar(m.f);
        expect(capa().querySelector('[data-cancelar-venta]')).toBeNull();
        expect(capa().querySelector('[data-recuperada]')?.textContent).toContain(
          'sí quedó registrada',
        );
        expect(localStorage.getItem(DIARIO)).toBeNull();
        expect(await violacionesAxe(capa())).toEqual([]);
        // «Volver» y entrar otra vez no pierde lo recuperado ni vuelve a consultar.
        pulsar('[data-volver]');
        await asentar(m.f);
        pulsar('[data-ver-reembolso]');
        await asentar(m.f);
        pulsar('[data-imprimir-recuperado]');
        await asentar(m.f);
        const c = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
        expect(c.request.method).toBe('GET');
        expect(c.request.params.getAll('reembolso')).toEqual(['pg-perdido']);
        m.ctl.expectNone((r) => r.method !== 'GET');
      });
    }

    async function reabrir(
      f: Awaited<ReturnType<typeof abrirCerrada>>['f'],
      ctl: HttpTestingController,
    ) {
      TestBed.inject(SuperposicionServicio).cerrarTodo();
      await asentar(f);
      boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
      await asentar(f);
      ctl
        .expectOne(`${VEN}/documentos/doc-1`)
        .flush({ ...DETALLE, saldoPorPagar: 0, estado: 'cancelado' });
      await asentar(f);
    }

    it('BR-VEN-009 (C7): consultado y cerrado sin imprimir, el comprobante se vuelve a ver sin cobrar ni reembolsar', async () => {
      const m = await abrirCerrada({ estado: 'cancelado' }, true);
      pulsar('[data-ver-reembolso]');
      await asentar(m.f);
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).flush({ pagoId: 'pg-perdido' });
      await asentar(m.f);
      for (const copia of ['false', 'true']) {
        await reabrir(m.f, m.ctl);
        expect(await violacionesAxe(capa())).toEqual([]);
        pulsar('[data-ver-comprobante-reembolso]');
        await asentar(m.f);
        const c = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
        expect(c.request.method).toBe('GET');
        expect(c.request.params.getAll('reembolso')).toEqual(['pg-perdido']);
        expect(c.request.params.get('copia')).toBe(copia);
        m.ctl.expectNone((r) => r.method !== 'GET');
      }
      // Solo identificadores y solo en memoria de la sesión (IT-012).
      expect(porVer().de('doc-1')).toEqual({
        documentoId: 'doc-1',
        pagoIds: ['pg-perdido'],
        abierto: true,
      });
      expect(localStorage.getItem('ven.reembolsos-por-ver')).toBeNull();
    });

    it('IT-166: consultado a mano tras fallar la red y cerrado sin imprimir, el camino sigue', async () => {
      const m = await abrirCerrada({ estado: 'cancelado' }, true);
      pulsar('[data-ver-reembolso]');
      await asentar(m.f);
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).error(new ProgressEvent('error'));
      await asentar(m.f);
      // Sin saberse, cerrar no quita nada: la operación sigue en el diario de dinero.
      await reabrir(m.f, m.ctl);
      pulsar('[data-ver-reembolso]');
      await asentar(m.f);
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).error(new ProgressEvent('error'));
      await asentar(m.f);
      pulsar('[data-consultar-anterior]');
      await asentar(m.f);
      m.ctl.expectOne(`${POS}/pagos/pg-perdido`).flush({ pagoId: 'pg-perdido' });
      await asentar(m.f);
      await reabrir(m.f, m.ctl);
      expect(capa().querySelector('[data-ver-comprobante-reembolso]')).not.toBeNull();
      m.ctl.expectNone((r) => r.method !== 'GET');
    });

    it('IT-166: cerrado antes de que responda la consulta, al volver se ofrece el comprobante', async () => {
      const m = await abrirCerrada({ estado: 'cancelado' }, true);
      pulsar('[data-ver-reembolso]');
      await asentar(m.f);
      const enVuelo = m.ctl.expectOne(`${POS}/pagos/pg-perdido`);
      TestBed.inject(SuperposicionServicio).cerrarTodo();
      await asentar(m.f);
      enVuelo.flush({ pagoId: 'pg-perdido' });
      await asentar(m.f);
      await reabrir(m.f, m.ctl);
      expect(capa().querySelector('[data-ver-comprobante-reembolso]')).not.toBeNull();
      m.ctl.expectNone((r) => r.method !== 'GET');
    });

    it('IT-166: confirmado con el detalle ya abierto (panel cerrado mientras enviaba), el botón aparece solo', async () => {
      const m = await abrirCerrada({ estado: 'cancelado' }, false);
      expect(capa().querySelector('[data-ver-comprobante-reembolso]')).toBeNull();
      porVer().recordar('doc-1', ['pago-1']);
      await m.f.whenStable();
      expect(capa().querySelector('[data-ver-comprobante-reembolso]')).not.toBeNull();
    });

    it('BR-VEN-009 (C7): si el reembolso no quedó registrado no se ofrece comprobante', async () => {
      const m = await abrirCerrada({ estado: 'cancelado' }, true);
      pulsar('[data-ver-reembolso]');
      await asentar(m.f);
      m.ctl
        .expectOne(`${POS}/pagos/pg-perdido`)
        .flush({}, { status: 404, statusText: 'No existe' });
      await asentar(m.f);
      await reabrir(m.f, m.ctl);
      expect(capa().querySelector('[data-ver-comprobante-reembolso]')).toBeNull();
    });

    it('sin nada en el diario no se ofrece la vista', async () => {
      await abrirCerrada({ estado: 'cancelado' }, false);
      expect(capa().querySelector('[data-ver-reembolso]')).toBeNull();
    });
  });

  it('sin permiso de consulta lo dice', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).textContent).toContain(
      'No tiene permiso para consultar las ventas',
    );
  });
});

describe('AC-VEN-T10: el detalle de una venta ajena sin permiso (DEC-351)', () => {
  afterEach(() => limpiar());

  const RUTA = `${VEN}/documentos/doc-1`;
  const DENEGADO = { codigo: 'core.permiso.denegado' };
  const PROHIBIDO = { status: 403, statusText: 'Forbidden' };
  const SIN_PERMISO = 'No tiene permiso para realizar esta acción.';

  async function abrir() {
    const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { id: 'doc-1' } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(
      ctl,
      permisos('ven.venta.crear', 'ven.devolucion.registrar', 'ven.venta.cancelar'),
    );
    const f = TestBed.createComponent(DocumentoDetalle);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const responder = async (cuerpo: object, estado?: { status: number; statusText: string }) => {
      ctl.expectOne(RUTA).flush(cuerpo, estado);
      await asentar(f);
    };
    const acciones = () => el.querySelectorAll('[data-devolver], [data-cancelar]').length;
    const error = () => el.querySelector('[data-error-detalle]')?.textContent ?? '';
    return { f, el, responder, acciones, error };
  }

  it('AC-VEN-T10: con 403 al abrir se ve el mensaje de permiso y no hay devolver ni cancelar', async () => {
    const m = await abrir();
    await m.responder(DENEGADO, PROHIBIDO);
    expect(m.error()).toContain(SIN_PERMISO);
    expect(m.acciones()).toBe(0);
    expect(m.el.querySelector('[data-folio]')).toBeNull();
  });

  it('AC-VEN-T10: si al recargar llega 403, se retira la venta ya mostrada y sus acciones', async () => {
    const m = await abrir();
    await m.responder(DETALLE);
    expect(m.acciones()).toBe(2);
    void (m.f.componentInstance as unknown as { cargar(): Promise<void> }).cargar();
    await m.responder(DENEGADO, PROHIBIDO);
    expect(m.error()).toContain(SIN_PERMISO);
    expect(m.acciones()).toBe(0);
    expect(m.el.querySelector('[data-folio]')).toBeNull();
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
