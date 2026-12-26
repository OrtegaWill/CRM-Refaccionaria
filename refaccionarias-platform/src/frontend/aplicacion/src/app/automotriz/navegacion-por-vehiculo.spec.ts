import { TestBed } from '@angular/core/testing';
import { FilasServicio } from '@ui/pesados';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  CONFIG_A,
  CONFIG_SIN_MOTOR,
  FICHA_A,
  PERMISOS_BUSQUEDA,
  RES_APLICA,
  RES_VERIFICAR,
  configurarAut,
  pendientes,
  peticion,
  respuestaDeBusqueda,
} from '../../pruebas/aut';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { NavegacionPorVehiculo } from './navegacion-por-vehiculo';

const CATEGORIA = {
  id: 't-0',
  clave: 'C0',
  nombre: 'Categoría de prueba',
  nivel: 'categoria',
  padreId: null,
  dependeDeMotor: false,
};
const TIPO_LIBRE = {
  id: 't-1',
  clave: 'T1',
  nombre: 'Tipo sin motor',
  nivel: 'tipo',
  padreId: 't-0',
  dependeDeMotor: false,
};
const TIPO_MOTOR = {
  id: 't-2',
  clave: 'T2',
  nombre: 'Tipo con motor',
  nivel: 'tipo',
  padreId: 't-0',
  dependeDeMotor: true,
};

async function montar(configs: object[] = [CONFIG_A], motor = 'Motor de prueba 1.0') {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...PERMISOS_BUSQUEDA));
  const f = TestBed.createComponent(NavegacionPorVehiculo);
  f.detectChanges();
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  // La navegación empieza por los pasos del vehículo, sin diálogo.
  peticion(ctl, 'vehiculos/marcas').flush(
    pagina([{ id: 'm-1', clave: 'MA', nombre: 'Marca de prueba', origen: 'empresa' }], 200),
  );
  await asentar(f);
  await elegirOpcion(() => asentar(f), el, 'Marca', 'Marca de prueba');
  peticion(ctl, 'vehiculos/modelos', { marcaId: 'm-1' }).flush(
    pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo de prueba', origen: 'empresa' }], 200),
  );
  await asentar(f);
  await elegirOpcion(() => asentar(f), el, 'Modelo', 'Modelo de prueba');
  peticion(ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1' }).flush(pagina(configs, 200));
  await asentar(f);
  await elegirOpcion(() => asentar(f), el, 'Año', '2020');
  peticion(ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', anio: '2020' }).flush(
    pagina(configs, 200),
  );
  await asentar(f);
  await elegirOpcion(() => asentar(f), el, 'Motor', motor);
  return { f, ctl, el };
}

describe('Navegación por vehículo (IT-032; SPEC-AUT-001 §5.1, FR-AUT-009, UC-AUT-01)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('marca, modelo, año y motor; después los tipos de parte de ese vehículo y las partes', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([CATEGORIA], 200));
    await asentar(m.f);
    expect(m.el.querySelector('[data-vehiculo]')?.textContent).toContain(
      'Marca de prueba Modelo de prueba 2020',
    );
    (m.el.querySelector('[data-tipo]') as HTMLElement).click();
    await asentar(m.f);
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1', padreId: 't-0' }).flush(
      pagina([TIPO_LIBRE, TIPO_MOTOR], 200),
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('Depende del motor');
    boton(m.el, 'Elegir Tipo sin motor')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'configuraciones/cf-1/partes', {
      tipoParteId: 't-1',
      pagina: '1',
      tamano: '50',
    }).flush(respuestaDeBusqueda([RES_APLICA, RES_VERIFICAR]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('COD-A1');
    expect(m.el.textContent).toContain('Verificar');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('criterio 2: un tipo que depende del motor, con un vehículo sin motor, no pide la lista y lo dice', async () => {
    const m = await montar([CONFIG_A, CONFIG_SIN_MOTOR], 'Sin motor registrado');
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-3' }).flush(pagina([TIPO_MOTOR], 200));
    await asentar(m.f);
    boton(m.el, 'Elegir Tipo con motor')?.click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-motor-requerido]')).not.toBeNull();
    expect(m.el.textContent).toContain('No se rellena con otro motor');
    expect(pendientes(m.ctl, 'configuraciones/cf-3/partes')).toEqual([]);
  });

  it('criterio 2: si lo pide el servidor (422), ofrece sus motores y repite con el elegido', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([TIPO_LIBRE], 200));
    await asentar(m.f);
    boton(m.el, 'Elegir Tipo sin motor')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'configuraciones/cf-1/partes').flush(
      {
        codigo: 'aut.configuracion.motor_requerido',
        motores: [{ configuracionId: 'cf-9', motor: 'Motor de prueba 9.0' }],
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-motor-requerido]') as HTMLElement;
    expect(aviso).not.toBeNull();
    await elegirOpcion(() => asentar(m.f), aviso, 'Motor del vehículo', 'Motor de prueba 9.0');
    peticion(m.ctl, 'configuraciones/cf-9/partes').flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('COD-A1');
  });

  it('las migas regresan un nivel: de las partes a los tipos y de ahí al vehículo', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([TIPO_LIBRE], 200));
    await asentar(m.f);
    boton(m.el, 'Elegir Tipo sin motor')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'configuraciones/cf-1/partes').flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    (m.el.querySelector('[data-miga-tipos]') as HTMLElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-tipos]')).not.toBeNull();
    (m.el.querySelector('[data-miga-vehiculo]') as HTMLElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('app-pasos-de-vehiculo')).not.toBeNull();
    expect(m.el.querySelector('[data-vehiculo]')).toBeNull();
    peticion(m.ctl, 'vehiculos/marcas').flush(pagina([], 200));
  });

  it('«ver las partes que no dependen del motor» pide sin tipo y muestra el aviso del servidor', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([], 200));
    await asentar(m.f);
    (m.el.querySelector('[data-todas]') as HTMLElement).click();
    await asentar(m.f);
    const q = peticion(m.ctl, 'configuraciones/cf-1/partes');
    expect(q.request.params.has('tipoParteId')).toBe(false);
    q.flush(
      respuestaDeBusqueda([RES_APLICA], {
        avisos: [{ codigo: 'aut.motor_requerido', tipoParteIds: ['t-2'] }],
      }),
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-aviso-motor]')).not.toBeNull();
  });

  it('una ficha desde las partes lleva el vehículo en contexto', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([TIPO_LIBRE], 200));
    await asentar(m.f);
    boton(m.el, 'Elegir Tipo sin motor')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'configuraciones/cf-1/partes').flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    boton(m.el, 'Ver la ficha de Pieza de prueba aplica')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'partes/k-1/ficha', { configuracionId: 'cf-1' }).flush(FICHA_A);
    await asentar(m.f);
    expect(capa().textContent).toContain('PRUEBA-0001');
  });

  it('sin permiso de consulta lo dice y no pide nada', async () => {
    const ctl = configurarAut();
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(NavegacionPorVehiculo);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).textContent).toContain('No tienes permiso');
  });

  it('si cambia la persona de la sesión, el vehículo y las partes se borran', async () => {
    const m = await montar();
    peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([TIPO_LIBRE], 200));
    await asentar(m.f);
    expect(m.el.querySelector('[data-vehiculo]')).not.toBeNull();
    const { SesionServicio } = await import('@nucleo');
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(m.el.querySelector('[data-vehiculo]')).toBeNull();
    expect(m.el.textContent).not.toContain('Marca de prueba Modelo de prueba 2020');
  });

  it('AC-IT-491-02: «Ver 50 filas» pide las partes del vehículo con 50 y vuelve a la página 1; apagado, las de 76 px que caben', async () => {
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe(): void {
          return;
        }
        disconnect(): void {
          return;
        }
      },
    );
    try {
      const m = await montar();
      TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
      TestBed.inject(FilasServicio).ajustarA(38 + 15 * 36); // caben 7 filas de 76 px
      peticion(m.ctl, 'tipos-parte', { configuracionId: 'cf-1' }).flush(pagina([TIPO_LIBRE], 200));
      await asentar(m.f);
      boton(m.el, 'Elegir Tipo sin motor')?.click();
      await asentar(m.f);
      peticion(m.ctl, 'configuraciones/cf-1/partes', {
        tipoParteId: 't-1',
        pagina: '1',
        tamano: '7',
      }).flush(respuestaDeBusqueda([RES_APLICA]));
      await asentar(m.f);
      (m.el.querySelector('[data-ver-50]') as HTMLInputElement).click();
      await asentar(m.f);
      peticion(m.ctl, 'configuraciones/cf-1/partes', {
        tipoParteId: 't-1',
        pagina: '1',
        tamano: '50',
      }).flush(respuestaDeBusqueda([RES_APLICA]));
    } finally {
      vi.unstubAllGlobals();
    }
  });
});
