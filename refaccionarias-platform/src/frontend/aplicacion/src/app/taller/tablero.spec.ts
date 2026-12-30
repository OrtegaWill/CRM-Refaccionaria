import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, limpiar } from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { Tablero } from './tablero';

const URL = `${TAL}/tablero`;
const TODAS = ['tal.orden.consultar', 'tal.orden.consultar_todas'];

const tarjeta = (folio: string, extra: object = {}) => ({
  ordenId: `id-${folio}`,
  folio,
  unidad: { id: 'u-1', identificador: 'ECO-1', descripcion: 'Unidad de prueba', placa: null },
  vehiculo: null,
  cliente: { id: 'c-1', nombre: 'Cliente Ficticio' },
  tecnico: { id: 'tec-1', nombre: 'Técnico Ficticio' },
  bahia: { id: 'b-1', codigo: 'B1', nombre: 'Bahía uno' },
  fechaPrometida: null,
  diasEnEstado: 2,
  alertas: [],
  ...extra,
});
const TABLERO = {
  generadoEn: '2026-12-13T10:00:00Z',
  truncado: false,
  columnas: [
    { estado: 'recibida', total: 0, tarjetas: [] },
    {
      estado: 'enProceso',
      total: 2,
      tarjetas: [
        tarjeta('S-000009', { alertas: ['retraso', 'refaccionFaltante', 'tramoAbierto'] }),
        tarjeta('S-000002', { tecnico: null, bahia: null }),
      ],
    },
  ],
};

function visibilidad(valor: 'visible' | 'hidden') {
  Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => valor });
}

async function montar(permisos = TODAS) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(Tablero);
  f.detectChanges();
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el };
}
type M = Awaited<ReturnType<typeof montar>>;

async function conDatos(datos: object = TABLERO): Promise<M> {
  const m = await montar();
  m.ctl.expectOne(URL).flush(datos);
  await asentar(m.f);
  return m;
}

function cambiar(el: HTMLElement, selector: string, valor: string | boolean) {
  const c = el.querySelector<HTMLInputElement>(selector)!;
  if (typeof valor === 'boolean') c.checked = valor;
  else c.value = valor;
  c.dispatchEvent(new Event('change'));
}

describe('Tablero del taller (IT-576; SPEC-TAL-001 §6.1, puntos 4 y 8)', () => {
  afterEach(() => {
    vi.useRealTimers();
    delete (document as unknown as Record<string, unknown>)['visibilityState'];
    limpiar();
  });

  it('cargando, columnas con contador, tarjetas en el orden del servidor, alertas con texto y axe', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-cargando]')).not.toBeNull();
    m.ctl.expectOne(URL).flush(TABLERO);
    await asentar(m.f);
    const columna = m.el.querySelector('[data-columna="enProceso"]')!;
    expect(columna.querySelector('[data-total]')!.textContent).toContain('(2)');
    const folios = Array.from(columna.querySelectorAll('[data-tarjeta] a')).map((a) =>
      a.textContent!.trim(),
    );
    expect(folios).toEqual(['S-000009', 'S-000002']);
    expect(columna.textContent).toContain('Retrasada');
    expect(columna.textContent).toContain('Falta refacción');
    expect(columna.textContent).toContain('Trabajo sin cerrar más de 12 horas');
    expect(columna.textContent).toContain('Sin asignar');
    expect(columna.textContent).toContain('Días en este estado: 2');
    expect(m.el.querySelector('[data-truncado]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('IT-670: región viva con el total tras cada lectura', async () => {
    const { el } = await conDatos();
    const a = el.querySelector('[data-anuncio]')!;
    expect(a.getAttribute('role')).toBe('status');
    expect(a.textContent).toContain('2 órdenes en el tablero.');
  });

  it('sin «tal.orden.consultar_todas» no se pide nada y lo dice', async () => {
    const m = await montar(['tal.orden.consultar']);
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-permiso]')).not.toBeNull();
    m.ctl.expectNone(URL);
  });

  it('el selector de columna elige la que se ve en pantalla angosta, con contador', async () => {
    const m = await conDatos();
    const opciones = Array.from(m.el.querySelectorAll('[data-selector-columna] option')).map((o) =>
      o.textContent!.trim(),
    );
    expect(opciones).toEqual(['Recibida (0)', 'En proceso (2)']);
    const elegida = () => m.el.querySelector('.columna.elegida')!.getAttribute('data-columna');
    expect(elegida()).toBe('enProceso');
    cambiar(m.el, '[data-selector-columna]', 'recibida');
    await asentar(m.f);
    expect(elegida()).toBe('recibida');
  });

  it('un refresco no cambia la columna que se ve sin haberla elegido; otro filtro, sí', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    visibilidad('visible');
    const m = await conDatos();
    const elegida = () => m.el.querySelector('.columna.elegida')!.getAttribute('data-columna');
    const conRecibida = {
      ...TABLERO,
      columnas: [
        { estado: 'recibida', total: 1, tarjetas: [tarjeta('S-000010')] },
        TABLERO.columnas[1],
      ],
    };
    vi.advanceTimersByTime(30_000);
    m.ctl.expectOne(URL).flush(conRecibida);
    await asentar(m.f);
    expect(elegida()).toBe('enProceso');

    cambiar(m.el, '[data-filtro-retrasadas]', true);
    m.ctl.expectOne(`${URL}?soloRetrasadas=true`).flush(conRecibida);
    await asentar(m.f);
    expect(elegida()).toBe('recibida');
  });

  it('los filtros mandan técnico, bahía y solo retrasadas, y las opciones no se vacían', async () => {
    const m = await conDatos();
    // Diseño 2026-12: técnico y bahía son combos del sistema, con «Todos»/«Todas» primero.
    await elegirOpcion(() => asentar(m.f), m.el, 'Técnico', 'Técnico Ficticio');
    m.ctl.expectOne(`${URL}?tecnicoId=tec-1`).flush(TABLERO);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Bahía', 'B1 · Bahía uno');
    m.ctl.expectOne(`${URL}?tecnicoId=tec-1&bahiaId=b-1`).flush(TABLERO);
    await asentar(m.f);
    cambiar(m.el, '[data-filtro-retrasadas]', true);
    m.ctl
      .expectOne(`${URL}?tecnicoId=tec-1&bahiaId=b-1&soloRetrasadas=true`)
      .flush({ ...TABLERO, columnas: [{ estado: 'recibida', total: 0, tarjetas: [] }] });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Nada coincide con los filtros.');
    // Las opciones no se vacían aunque el filtro deje la lista sin tarjetas.
    expect(
      (m.f.componentInstance as unknown as { opcionesTecnico(): unknown[] }).opcionesTecnico(),
    ).toHaveLength(2);
    boton(m.el, 'Quitar filtros')!.click();
    m.ctl.expectOne(URL).flush(TABLERO);
  });

  it('avisa el truncado y cuántas no caben', async () => {
    const m = await conDatos({
      ...TABLERO,
      truncado: true,
      columnas: [{ estado: 'enProceso', total: 5, tarjetas: [tarjeta('S-000001')] }],
    });
    expect(m.el.querySelector('[data-truncado]')).not.toBeNull();
    expect(m.el.querySelector('[data-faltan]')!.textContent).toContain('4 más');
  });

  it('vacío sin filtros', async () => {
    const m = await conDatos({ ...TABLERO, columnas: [] });
    expect(m.el.textContent).toContain('No hay órdenes abiertas.');
  });

  it('error con «Reintentar»', async () => {
    const m = await montar();
    m.ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    boton(m.el, 'Reintentar')!.click();
    m.ctl.expectOne(URL).flush(TABLERO);
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).toBeNull();
  });

  it('se relee cada 30 s visible y al volver; oculta, no', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    visibilidad('visible');
    const m = await conDatos();
    vi.advanceTimersByTime(30_000);
    m.ctl.expectOne(URL).flush(TABLERO);
    await asentar(m.f);

    visibilidad('hidden');
    document.dispatchEvent(new Event('visibilitychange'));
    vi.advanceTimersByTime(90_000);
    m.ctl.expectNone(URL);

    visibilidad('visible');
    document.dispatchEvent(new Event('visibilitychange'));
    m.ctl.expectOne(URL).flush(TABLERO);
  });

  it('un refresco que falla conserva lo leído y lo dice', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    visibilidad('visible');
    const m = await conDatos();
    vi.advanceTimersByTime(30_000);
    m.ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Se muestra la última lectura.');
    expect(m.el.textContent).toContain('S-000009');
  });

  it('diseño 2026-12: el técnico vuelve a «Todos» y la bahía a «Todas»', async () => {
    const m = await conDatos();
    await elegirOpcion(() => asentar(m.f), m.el, 'Técnico', 'Técnico Ficticio');
    m.ctl.expectOne(`${URL}?tecnicoId=tec-1`).flush(TABLERO);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Técnico', 'Todos');
    m.ctl.expectOne(URL).flush(TABLERO);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Bahía', 'B1 · Bahía uno');
    m.ctl.expectOne(`${URL}?bahiaId=b-1`).flush(TABLERO);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Bahía', 'Todas');
    m.ctl.expectOne(URL).flush(TABLERO);
  });

  it('diseño 2026-12: indicadores de abiertas, retrasadas, esperando al cliente y listas para entregar', async () => {
    const m = await conDatos({
      ...TABLERO,
      columnas: [
        {
          estado: 'presupuestada',
          total: 2,
          tarjetas: [tarjeta('S-000010', { alertas: ['retraso'] })],
        },
        { estado: 'listaEntrega', total: 1, tarjetas: [tarjeta('S-000011')] },
      ],
    });
    const cifra = (id: string) =>
      m.el.querySelector(`[data-indicador="${id}"] .cifra`)?.textContent?.trim();
    expect(cifra('abiertas')).toBe('3');
    expect(cifra('retrasadas')).toBe('1');
    expect(cifra('cliente')).toBe('2');
    expect(cifra('entrega')).toBe('1');
  });
  it('IT-1361: con permiso de parámetros, el aviso de configuración aparece dentro del tablero', async () => {
    const m = await montar([...TODAS, 'core.parametro.editar']);
    m.ctl.expectOne(URL).flush(TABLERO);
    m.ctl
      .expectOne((r) => r.url === `${API}/core/parametros` && r.params.get('modulo') === 'tal')
      .flush({
        datos: [
          { codigo: 'tal.presupuesto_vigencia_dias', valorEfectivo: '' },
          { codigo: 'tal.concepto_mano_obra_libre', valorEfectivo: '' },
        ],
        pagina: 1,
        tamano: 200,
        total: 2,
      });
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-falta-configurar-taller]');
    expect(aviso).not.toBeNull();
    expect(aviso!.textContent).toContain('Falta configurar para operar el taller');
    expect(m.el.querySelector('[data-columna="enProceso"]')).not.toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('IT-1361: con los permisos de siempre no se pide /core/parametros ni hay aviso', async () => {
    const m = await conDatos();
    m.ctl.expectNone((r) => r.url === `${API}/core/parametros`);
    expect(m.el.querySelector('[data-falta-configurar-taller]')).toBeNull();
  });
});
