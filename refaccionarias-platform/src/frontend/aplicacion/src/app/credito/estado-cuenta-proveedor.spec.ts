import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion, terceroBuscado } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ImpresionServicio } from '../ventas/impresion';
import { ESTADO_PROVEEDOR, FIN, PROVEEDOR_SFP } from './datos-de-prueba';
import {
  EstadoDeCuentaProveedor,
  htmlDeEstadoDeCuentaProveedor,
  periodoComoInstantes,
} from './estado-cuenta-proveedor';

const OTRO = { ...PROVEEDOR_SFP, id: 'pv-2', nombre: 'Proveedor de prueba dos' };
const URL = `${FIN}/por-pagar/estado-cuenta/pv-1`;
const DESDE = 'Desde (AAAA-MM-DD, opcional)';
const HASTA = 'Hasta (AAAA-MM-DD, opcional)';

async function montar(concedidos: string[] = ['fin.cxp.consultar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...concedidos));
  const f = TestBed.createComponent(EstadoDeCuentaProveedor);
  const esperar = () => asentar(f);
  f.detectChanges();
  await esperar();
  return { ctl, f, esperar, el: f.nativeElement as HTMLElement };
}

async function conProveedor(concedidos?: string[]) {
  const m = await montar(concedidos);
  (await terceroBuscado(m.el, 'Proveedor', m.esperar, m.ctl)).flush(
    pagina([PROVEEDOR_SFP, OTRO], 20),
  );
  await m.esperar();
  await elegirOpcion(m.esperar, m.el, 'Proveedor', 'Proveedor de prueba');
  return m;
}

type M = Awaited<ReturnType<typeof montar>>;

async function consultar(m: M) {
  boton(m.el, 'Consultar')?.click();
  await m.esperar();
}

const texto = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
const celdas = (fila: Element) => [...fila.querySelectorAll('td')].map((t) => texto(t));

describe('IT-636: estado de cuenta del proveedor (SPEC-FIN-002 §5.2, AC-V1B-17)', () => {
  afterEach(() => limpiar());

  it('AC-V1B-17: pinta saldos, movimientos y abiertos como los dice el servidor, sin recalcular', async () => {
    const m = await conProveedor();
    await consultar(m);
    const q = m.ctl.expectOne((r) => r.url === URL);
    expect(q.request.method).toBe('GET');
    expect(q.request.params.keys()).toEqual([]);
    q.flush(ESTADO_PROVEEDOR);
    await m.esperar();
    expect(texto(m.el.querySelector('[data-saldo-inicial]'))).toContain('111.11');
    expect(texto(m.el.querySelector('[data-saldo-final]'))).toContain('654.32');
    expect(texto(m.el.querySelector('[data-saldo-favor]'))).toContain('88.80');
    const movs = [...m.el.querySelectorAll('[data-movimiento]')].map(celdas);
    expect(movs.length).toBe(4);
    expect(movs[0].slice(1, 3)).toEqual(['Documento por pagar', 'FP-301']);
    expect(movs[0][6]).toContain('1,234.56');
    expect(movs[1].slice(1, 4)).toEqual(['Pago', 'FP-301', 'PP-000017']);
    expect(movs[1][6]).toContain('777.77');
    expect(movs[2].slice(1, 4)).toEqual(['Cancelación', 'FP-302', 'Documento del proveedor']);
    expect(movs[3].slice(1, 4)).toEqual(['ajusteRaro', 'FP-302', 'fin.otro_origen']);
    expect(movs[3][6]).toContain('690.02');
    const abiertos = [...m.el.querySelectorAll('[data-abierto]')].map(celdas);
    expect(abiertos[0][0]).toBe('FP-301');
    expect(abiertos[0].slice(1, 3)).toEqual(['2026-11-03', '2026-11-20']);
    expect(abiertos[0][4]).toContain('600.00');
    expect(abiertos[0][5]).toBe('4 días');
    expect(abiertos[0][6]).toBe('2026-11-28');
    expect(abiertos[1][6]).toBe('Sin programar');
  });

  it('D1: el periodo viaja como instantes del día del equipo; el día «hasta» queda dentro', async () => {
    const m = await conProveedor();
    escribir(campoPorEtiqueta(m.el, DESDE), '2026-10-01');
    escribir(campoPorEtiqueta(m.el, HASTA), '2026-10-31');
    await m.esperar();
    await consultar(m);
    const q = m.ctl.expectOne((r) => r.url === URL);
    const desde = q.request.params.get('desde') as string;
    const hasta = q.request.params.get('hasta') as string;
    expect(desde).toBe(new Date(2026, 9, 1).toISOString());
    expect(hasta).toBe(new Date(2026, 10, 1).toISOString());
    // Un movimiento a las 23:30 del 31 (hora del equipo) cumple `fecha < hasta`; el 1 de noviembre a las 00:00, no.
    expect(new Date(2026, 9, 31, 23, 30).getTime()).toBeLessThan(new Date(hasta).getTime());
    expect(new Date(2026, 10, 1).getTime()).not.toBeLessThan(new Date(hasta).getTime());
    expect(desde).not.toContain('+');
    q.flush(ESTADO_PROVEEDOR);
    await m.esperar();
  });

  it('una fecha mal escrita no consulta', async () => {
    const m = await conProveedor();
    escribir(campoPorEtiqueta(m.el, HASTA), '2026-02-30');
    await m.esperar();
    await consultar(m);
    m.ctl.expectNone((r) => r.url === URL);
    expect(texto(m.el.querySelector('[data-error-fechas]'))).toContain('AAAA-MM-DD');
  });

  it('el error del servidor va en su lugar y se puede reintentar', async () => {
    const m = await conProveedor();
    await consultar(m);
    m.ctl
      .expectOne((r) => r.url === URL)
      .flush(
        { codigo: 'fin.permiso_denegado', mensaje: 'x' },
        { status: 403, statusText: 'Forbidden' },
      );
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-imprimir]')).toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO_PROVEEDOR);
    await m.esperar();
    expect(m.el.querySelector('[data-resumen]')).not.toBeNull();
  });

  describe('lo pintado es de lo que dicen los filtros', () => {
    const sinEstado = (el: HTMLElement) => {
      expect(el.querySelector('[data-resumen]')).toBeNull();
      expect(el.querySelector('[data-imprimir]')).toBeNull();
      expect(el.textContent).not.toContain('Cargando estado de cuenta');
    };

    it('la respuesta atrasada del proveedor anterior no se pinta ni se imprime', async () => {
      const m = await conProveedor();
      await consultar(m);
      const q = m.ctl.expectOne((r) => r.url === URL);
      await elegirOpcion(m.esperar, m.el, 'Proveedor', 'Proveedor de prueba dos');
      sinEstado(m.el);
      q.flush(ESTADO_PROVEEDOR);
      await m.esperar();
      sinEstado(m.el);
    });

    it('al cambiar de proveedor se quita lo que ya estaba pintado', async () => {
      const m = await conProveedor();
      await consultar(m);
      m.ctl.expectOne((r) => r.url === URL).flush(ESTADO_PROVEEDOR);
      await m.esperar();
      expect(m.el.querySelector('[data-resumen]')).not.toBeNull();
      await elegirOpcion(m.esperar, m.el, 'Proveedor', 'Proveedor de prueba dos');
      sinEstado(m.el);
    });

    for (const etiqueta of [DESDE, HASTA])
      it(`cambiar «${etiqueta}» descarta lo pintado y lo que venía en camino`, async () => {
        const m = await conProveedor();
        await consultar(m);
        const q = m.ctl.expectOne((r) => r.url === URL);
        escribir(campoPorEtiqueta(m.el, etiqueta), '2026-11-01');
        await m.esperar();
        q.flush(ESTADO_PROVEEDOR);
        await m.esperar();
        sinEstado(m.el);
      });
  });

  it('imprime todos los movimientos y documentos abiertos, con los importes y el periodo consultados', async () => {
    const m = await conProveedor();
    escribir(campoPorEtiqueta(m.el, DESDE), '2026-11-01');
    await m.esperar();
    await consultar(m);
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO_PROVEEDOR);
    await m.esperar();
    const imprimir = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(true);
    boton(m.el, 'Imprimir')?.click();
    await m.esperar();
    expect(imprimir).toHaveBeenCalledTimes(1);
    const html = imprimir.mock.calls[0][0];
    expect(html).toContain('Proveedor de prueba');
    expect(html).toContain('2026-11-01 a hoy');
    expect(html.match(/<tr><td>\d{4}-\d{2}-\d{2}<\/td>/g)?.length).toBe(4);
    for (const s of [
      'FP-301',
      'FP-302',
      'FP-303',
      'PP-000017',
      'Documento del proveedor',
      'ajusteRaro',
    ])
      expect(html).toContain(s);
    for (const s of ['111.11', '1,234.56', '777.77', '690.02', '654.32', '88.80', '2026-11-28'])
      expect(html).toContain(s);
    expect(html).not.toContain('com.documento_proveedor');
  });

  it('IT-1276: si no se pudo imprimir, lo dice en usted', async () => {
    const m = await conProveedor();
    await consultar(m);
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO_PROVEEDOR);
    await m.esperar();
    vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(false);
    boton(m.el, 'Imprimir')?.click();
    await m.esperar();
    expect(texto(m.el.querySelector('[data-error-impresion]'))).toBe(
      'No se pudo imprimir. El estado de cuenta sigue aquí: vuelva a intentarlo.',
    );
  });

  it('con solo fin.cxp.consultar se ve y se consulta; sin ninguno de los dos, no', async () => {
    const m = await conProveedor(['fin.cxp.consultar']);
    expect(m.el.querySelector('ui-estado-vacio')).toBeNull();
    expect(m.el.querySelector('[data-consultar]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const sin = await montar(['fin.abono.registrar', 'fin.credito.administrar']);
    expect(texto(sin.el)).toContain('No tienes permiso para ver estados de cuenta de proveedores');
    expect(sin.el.querySelector('[data-consultar]')).toBeNull();
  });

  it('sin violaciones de accesibilidad, con el estado pintado', async () => {
    const m = await conProveedor(['fin.cxp.administrar']);
    await consultar(m);
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO_PROVEEDOR);
    await m.esperar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

describe('IT-636: funciones puras del estado de cuenta del proveedor', () => {
  it('periodoComoInstantes: sin fechas no manda nada; fin de mes y de año pasan al día siguiente', () => {
    expect(periodoComoInstantes('', '')).toEqual({ desde: null, hasta: null });
    expect(periodoComoInstantes('', '2026-12-31').hasta).toBe(new Date(2027, 0, 1).toISOString());
  });

  it('lo impreso se escapa', () => {
    const html = htmlDeEstadoDeCuentaProveedor({
      datos: { ...ESTADO_PROVEEDOR, proveedor: { id: 'pv-1', nombre: '<b>x</b>' } },
      desde: '',
      hasta: '',
    });
    expect(html).toContain('&lt;b&gt;x&lt;/b&gt;');
  });

  it('IT-768 impreso: cada encabezado declara scope y cada tabla tiene nombre; el texto no cambia', () => {
    const html = htmlDeEstadoDeCuentaProveedor({
      datos: ESTADO_PROVEEDOR,
      desde: '',
      hasta: '',
    });
    expect(html.match(/<th\b/g)).toHaveLength(14);
    expect(html.match(/<th scope="col"[ >]/g)).toHaveLength(14);
    expect(html).toContain('<table aria-label="Movimientos">');
    expect(html).toContain('<table aria-label="Documentos abiertos">');
    for (const t of ['Fecha', 'Movimiento', 'Folio', 'Referencia', 'Cargo', 'Abono', 'Saldo']) {
      expect(html).toContain(`>${t}</th>`);
    }
    for (const t of ['Folio del proveedor', 'Vence', 'Importe', 'Vencido', 'Programado']) {
      expect(html).toContain(`>${t}</th>`);
    }
  });
});
