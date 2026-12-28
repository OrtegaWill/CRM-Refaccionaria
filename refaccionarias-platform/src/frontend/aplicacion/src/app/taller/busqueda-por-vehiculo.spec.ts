import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO, Entorno } from '@nucleo';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { API, TERMINAL_DE_PRUEBA, asentar } from '../../pruebas/aplicacion';
import { BusquedaPorVehiculo, type ParteElegida } from './busqueda-por-vehiculo';

const AUT = `${API}/aut`;
const PERMISOS = ['cat.producto.consultar', 'ter.unidad.administrar'].map((permiso) => ({
  permiso,
  limite: null,
}));

function montar(opciones: { aut?: boolean; modulos?: string[]; permisos?: typeof PERMISOS } = {}) {
  TestBed.configureTestingModule({
    providers: [
      {
        provide: ENTORNO,
        useValue: {
          urlApi: API,
          tokenTerminal: TERMINAL_DE_PRUEBA,
          banderas: { aut: opciones.aut ?? true },
        } as Entorno,
      },
      provideHttpClient(),
      provideHttpClientTesting(),
      {
        provide: SesionServicio,
        useValue: {
          permisos: () => opciones.permisos ?? PERMISOS,
          modulosDeLaPc: () => opciones.modulos ?? ['*'],
        },
      },
    ],
  });
  const ctl = TestBed.inject(HttpTestingController);
  const f = TestBed.createComponent(BusquedaPorVehiculo);
  f.componentRef.setInput('unidadId', 'u-1');
  const elegidos: ParteElegida[] = [];
  f.componentInstance.elegido.subscribe((p) => elegidos.push(p));
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement, elegidos };
}

describe('Búsqueda por vehículo del presupuesto (IT-1120; SPEC-TAL-002 §6.1 punto 4; BR-AUT-001)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('AC-1120-1: pide las partes de la configuración de la unidad y entrega la elegida', async () => {
    const m = montar();
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/unidades/u-1/vehiculo`)
      .flush({ unidadId: 'u-1', configuracionId: 'cfg-7', configuracion: null, version: 1 });
    await asentar(m.f);
    m.el.querySelector<HTMLButtonElement>('[data-por-vehiculo-abrir]')!.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((x) => x.url === `${AUT}/configuraciones/cfg-7/partes`);
    q.flush({
      datos: [
        {
          conceptoId: 'c-9',
          codigo: 'BAL-1',
          nombre: 'Balata ficticia',
          compatibilidad: 'aplica',
          tipoOpcion: 'original',
        },
      ],
      pagina: 1,
      tamano: 20,
      total: 1,
    });
    await asentar(m.f);
    m.el.querySelector<HTMLButtonElement>('[data-por-vehiculo-resultado="c-9"]')!.click();
    expect(m.elegidos).toEqual([{ id: 'c-9', codigo: 'BAL-1', nombre: 'Balata ficticia' }]);
  });

  const sinOpcion: [string, Parameters<typeof montar>[0]][] = [
    ['bandera aut apagada', { aut: false }],
    ['PC sin módulo aut', { modulos: ['cat', 'taller'] }],
    ['sin permiso de lectura de AUT', { permisos: PERMISOS.slice(1) }],
    ['sin permiso de unidad', { permisos: PERMISOS.slice(0, 1) }],
  ];
  for (const [nombre, opciones] of sinOpcion)
    it(`AC-1120-2: ${nombre}: no hay opción y no sale petición a /aut`, async () => {
      const m = montar(opciones);
      await asentar(m.f);
      expect(m.el.querySelector('[data-por-vehiculo-abrir]')).toBeNull();
      m.ctl.expectNone((x) => x.url.startsWith(AUT));
    });

  it('AC-1120-2: 404 del vehículo = sin opción, sin error', async () => {
    const m = montar();
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/unidades/u-1/vehiculo`)
      .flush({}, { status: 404, statusText: 'Not Found' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-vehiculo-abrir]')).toBeNull();
    expect(m.el.textContent!.trim()).toBe('');
    m.ctl.expectNone((x) => x.url.includes('/partes'));
  });

  it('AC-1120-2: vehículo sin configuración = sin opción', async () => {
    const m = montar();
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/unidades/u-1/vehiculo`)
      .flush({ unidadId: 'u-1', configuracionId: null, configuracion: null, version: 1 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-vehiculo-abrir]')).toBeNull();
  });
});
