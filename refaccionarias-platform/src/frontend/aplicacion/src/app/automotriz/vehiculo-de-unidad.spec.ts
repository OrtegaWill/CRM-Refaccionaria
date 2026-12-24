import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  esperarPeticion,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { AUT } from '../../pruebas/aut';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Unidades } from '../terceros/unidades';
import { SECCIONES_DE_UNIDAD } from '../terceros/secciones-de-unidad';
import { seccionVehiculoDeUnidad } from './seccion-de-unidad';

const U = {
  id: 'u-1',
  tipoUnidadId: 'tu-1',
  tipoUnidad: { id: 'tu-1', nombre: 'Tipo de prueba' },
  identificador: 'AB-123',
  descripcion: 'Unidad de prueba',
  medidaUso: 'kilometros',
  lecturaUso: 1500,
  estado: 'activa',
  propietarioActual: { terceroId: 't-1', nombre: 'Ana Pérez', desde: '2026-11-01T10:00:00-06:00' },
  version: 7,
};
const VEH = `${AUT}/unidades/u-1/vehiculo`;
const SIN_DATOS = {
  unidadId: 'u-1',
  configuracionId: null,
  configuracion: null,
  numeroSerie: null,
  placa: null,
  version: 0,
};
const CON_DATOS = {
  unidadId: 'u-1',
  configuracionId: 'cf-1',
  configuracion: {
    marca: 'Marca de prueba',
    modelo: 'Modelo de prueba',
    anio: 2020,
    motor: 'Motor de prueba 1.0',
    region: 'MX',
  },
  numeroSerie: 'ABCDEFGH123456789',
  placa: 'PRU123',
  version: 4,
};

async function montar(aut: boolean, p = ['ter.unidad.administrar']) {
  const entorno = { banderas: { aut } };
  const ctl = configurar([], entorno, [
    { provide: SECCIONES_DE_UNIDAD, multi: true, useValue: seccionVehiculoDeUnidad(entorno) },
  ]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Unidades);
  f.detectChanges();
  ctl.expectOne(`${API}/ter/unidades?pagina=1&tamano=50&estado=activa`).flush(pagina([U]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Diseño 2026-12: las secciones de la unidad están en «Más acciones» de su fila. */
async function desdeMas(m: Awaited<ReturnType<typeof montar>>, nombre: string) {
  (m.el.querySelector('[data-mas-acciones]') as HTMLElement).click();
  await asentar(m.f);
  return boton(document.querySelector('.ui-dialogo') as HTMLElement, nombre);
}

async function abrirPanel(m: Awaited<ReturnType<typeof montar>>, datos: object) {
  (await desdeMas(m, 'Vehículo de la unidad AB-123'))?.click();
  (await esperarPeticion(m.ctl, VEH)).flush(datos);
  await asentar(m.f);
}

const enviar = () =>
  (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
    new Event('submit', { cancelable: true }),
  );

describe('Vehículo de la unidad (IT-032; SPEC-AUT-001 §5.1, FR-AUT-011 y 012)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('con la bandera aut apagada, la unidad no cambia en nada: no hay sección de vehículo', async () => {
    const m = await montar(false);
    expect(await desdeMas(m, 'Vehículo de la unidad AB-123')).toBeNull();
  });

  it('con la bandera encendida y sin ter.unidad.administrar la sección tampoco aparece', async () => {
    configurar();
    const entorno = { banderas: { aut: true } };
    expect(seccionVehiculoDeUnidad(entorno).visible(permisos('cat.producto.consultar'))).toBe(
      false,
    );
    expect(seccionVehiculoDeUnidad(entorno).visible(permisos('ter.unidad.administrar'))).toBe(true);
    expect(
      seccionVehiculoDeUnidad({ banderas: { aut: false } }).visible(
        permisos('ter.unidad.administrar'),
      ),
    ).toBe(false);
  });

  it('una unidad sin datos de vehículo se admite: GET con version 0 y todo opcional; guardar solo lo escrito', async () => {
    const m = await montar(true);
    await abrirPanel(m, SIN_DATOS);
    expect(capa().textContent).toContain('Sin vehículo registrado');
    expect(capa().textContent).toContain('no son obligatorios');
    escribir(campoPorEtiqueta(capa(), 'Placa'), 'pru 123');
    enviar();
    await asentar(m.f);
    const q = m.ctl.expectOne(VEH);
    expect(q.request.method).toBe('PUT');
    // Sin version (crea) y sin campos vacíos; mayúsculas y sin espacios.
    expect(q.request.body).toEqual({ placa: 'PRU123' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...SIN_DATOS, placa: 'PRU123', version: 1 });
    await asentar(m.f);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('criterio 8: una unidad sin placa ni serie se guarda; con serie de formato extraño avisa y no bloquea', async () => {
    const m = await montar(true);
    await abrirPanel(m, { ...SIN_DATOS });
    escribir(campoPorEtiqueta(capa(), 'Número de serie'), 'serie corta 1');
    await asentar(m.f);
    expect(capa().querySelector('[data-aviso-serie]')).not.toBeNull();
    enviar();
    await asentar(m.f);
    const q = m.ctl.expectOne(VEH);
    expect(q.request.body).toEqual({ numeroSerie: 'SERIECORTA1' });
    q.flush({
      ...SIN_DATOS,
      numeroSerie: 'SERIECORTA1',
      version: 1,
      advertencias: [{ codigo: 'aut.unidad.serie_no_estandar' }],
    });
    await asentar(m.f);
    // Se guardó igual y se queda el aviso del servidor a la vista.
    expect(capa().querySelector('[data-advertencia-servidor]')).not.toBeNull();
  });

  it('un número de serie estándar no avisa', async () => {
    const m = await montar(true);
    await abrirPanel(m, SIN_DATOS);
    escribir(campoPorEtiqueta(capa(), 'Número de serie'), 'abcdefgh123456789');
    await asentar(m.f);
    expect(capa().querySelector('[data-aviso-serie]')).toBeNull();
  });

  it('con datos, manda solo lo que cambió y version; vaciar la placa va como null', async () => {
    const m = await montar(true);
    await abrirPanel(m, CON_DATOS);
    expect(capa().textContent).toContain('Marca de prueba Modelo de prueba 2020');
    escribir(campoPorEtiqueta(capa(), 'Placa'), '');
    enviar();
    await asentar(m.f);
    const q = m.ctl.expectOne(VEH);
    expect(q.request.body).toEqual({ placa: null, version: 4 });
    q.flush({ ...CON_DATOS, placa: null, version: 5 });
  });

  it('una serie repetida la rechaza el servidor y lo dice en el panel', async () => {
    const m = await montar(true);
    await abrirPanel(m, SIN_DATOS);
    escribir(campoPorEtiqueta(capa(), 'Número de serie'), 'ABCDEFGH123456789');
    enviar();
    await asentar(m.f);
    m.ctl
      .expectOne(VEH)
      .flush({ codigo: 'aut.unidad.numero_serie_repetido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().textContent).toContain('ya pertenece a otra unidad');
    expect(document.querySelector('.ui-panel-lateral')).not.toBeNull();
  });

  it('una unidad de baja o inexistente se dice con su error', async () => {
    const m = await montar(true);
    (await desdeMas(m, 'Vehículo de la unidad AB-123'))?.click();
    (await esperarPeticion(m.ctl, VEH)).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(capa().querySelector('[data-error]')).not.toBeNull();
  });

  it('axe, con el panel abierto', async () => {
    const m = await montar(true);
    await abrirPanel(m, CON_DATOS);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('si cambia la persona de la sesión, el panel se cierra y no queda nada capturado', async () => {
    const m = await montar(true);
    await abrirPanel(m, CON_DATOS);
    escribir(campoPorEtiqueta(capa(), 'Placa'), 'OTRA999');
    const { SesionServicio } = await import('@nucleo');
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });
});
