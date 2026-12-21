import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { SesionServicio } from '@nucleo';
import { EntradaDeTicket } from '@nucleo/ventas';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  FICHA_A,
  PERMISOS_BUSQUEDA,
  RES_APLICA,
  RES_SIN_APLICACION,
  RES_SIN_VEHICULO,
  RES_VERIFICAR,
  elegirVehiculoPorDialogo,
  peticion,
  respuestaDeBusqueda,
} from '../../pruebas/aut';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { BusquedaMostrador } from './busqueda-mostrador';
import { contextoDeVehiculo } from './comun-aut';
import { DatosDeFicha, FichaDeParte } from './ficha-parte';
import { NavegacionPorVehiculo } from './navegacion-por-vehiculo';

const ENCENDIDAS = { aut: true, venPos: true, cotizaciones: true };
const CON_COTIZAR = [...PERMISOS_BUSQUEDA, 'ven.cotizacion.crear'];
const VEHICULO = 'Marca de prueba Modelo de prueba 2020 · motor Motor de prueba 1.0';
const CONTEXTO = { tipo: 'aut.configuracion', id: 'cf-1', texto: `Vehículo: ${VEHICULO}` };
const OTRO = { tipo: 'aut.configuracion', id: 'cf-9', texto: 'Vehículo: otro de prueba' };
const PREVIA = { conceptoId: 'k-0', codigo: 'COD-0', nombre: 'Pieza previa de prueba' };
const AGREGAR = 'Agregar Pieza de prueba aplica a la cotización';

async function sesion(banderas: Record<string, boolean> = ENCENDIDAS, p = CON_COTIZAR) {
  const ctl = configurar([], { banderas: banderas as never });
  await conSesion(ctl, permisos(...p));
  return { ctl, entrada: TestBed.inject(EntradaDeTicket) };
}

async function mostrador(banderas?: Record<string, boolean>, p = CON_COTIZAR) {
  const s = await sesion(banderas, p);
  const f = TestBed.createComponent(BusquedaMostrador);
  f.detectChanges();
  if (p.includes('cat.precio.consultar'))
    s.ctl.expectOne((r) => r.url.endsWith('/cat/listas-precio')).flush(pagina([], 200));
  await asentar(f);
  return { ...s, f, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof mostrador>>;

async function escribirBusqueda(m: M, q: string) {
  escribir(m.el.querySelector('ui-busqueda input'), q);
  await new Promise((r) => setTimeout(r, 320));
}

async function conVehiculo(datos: object[] = [RES_APLICA, RES_VERIFICAR, RES_SIN_APLICACION]) {
  const m = await mostrador();
  await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
  await asentar(m.f);
  peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(respuestaDeBusqueda(datos));
  await asentar(m.f);
  return m;
}

async function pulsar(m: { f: ComponentFixture<unknown> }, raiz: ParentNode, nombre: string) {
  const b = boton(raiz, nombre) as HTMLButtonElement;
  expect(b).not.toBeNull();
  b.focus();
  b.click();
  await asentar(m.f);
}

describe('El texto del contexto (IT-208; SPEC-AUT-001, D-13)', () => {
  it('el texto va sin saltos ni controles y recortado a 200, con o sin motor', () => {
    expect(contextoDeVehiculo('cf-3', 'Marca Modelo 2020 · sin motor registrado')).toEqual({
      tipo: 'aut.configuracion',
      id: 'cf-3',
      texto: 'Vehículo: Marca Modelo 2020 · sin motor registrado',
    });
    expect(contextoDeVehiculo('cf-1', 'a\nb\tc').texto).toBe('Vehículo: a b c');
    expect(contextoDeVehiculo('cf-1', 'x'.repeat(400)).texto).toHaveLength(200);
  });
});

/** Solo para tener un componente que asentar mientras se mira el panel. */
@Component({ template: '' })
class BarraVacia {}

describe('El vehículo de la búsqueda llega a la cotización (IT-208; SPEC-AUT-001, D-13)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('CP-VEN-54: desde la búsqueda, la parte entra con su vehículo; «verificar» lo dice; «Ir a cotizar» abre la venta', async () => {
    const m = await conVehiculo();
    await pulsar(m, m.el, AGREGAR);
    expect(m.entrada.lineas()).toEqual([
      { conceptoId: 'k-1', codigo: 'COD-A1', nombre: 'Pieza de prueba aplica' },
    ]);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
    await pulsar(m, m.el, 'Agregar Pieza de prueba verificar a la cotización');
    expect(m.entrada.lineas()).toHaveLength(2);
    expect(m.el.querySelector('[data-contador]')?.textContent).toContain('Partes para cotizar: 2');
    expect(await violacionesAxe(m.el)).toEqual([]);
    const ir = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await pulsar(m, m.el, 'Ir a cotizar');
    expect(ir).toHaveBeenCalledWith('/venta');
  });

  it('Enter sobre el botón del renglón no abre además la ficha', async () => {
    const m = await conVehiculo([RES_APLICA]);
    const b = boton(m.el, AGREGAR)!;
    b.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.includes('/ficha'));
  });

  const dobleClic = (el: Element) =>
    el.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, cancelable: true }));

  it('IT-748: el doble clic en la fila agrega la parte como el botón, una sola vez, con su vehículo', async () => {
    const m = await conVehiculo([RES_APLICA]);
    dobleClic(m.el.querySelector('[data-indice]')!);
    await asentar(m.f);
    expect(m.entrada.lineas()).toEqual([
      { conceptoId: 'k-1', codigo: 'COD-A1', nombre: 'Pieza de prueba aplica' },
    ]);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
    m.ctl.expectNone((r) => r.url.includes('/ficha'));
  });

  it('IT-748: doble clic sobre el botón interno no agrega por la fila; sin aplicación, dos dobles clics piden una sola confirmación', async () => {
    const m = await conVehiculo([RES_APLICA, RES_SIN_APLICACION]);
    dobleClic(boton(m.el, AGREGAR)!);
    await asentar(m.f);
    expect(m.entrada.hay()).toBe(false);
    const celda = m.el.querySelectorAll('[data-indice]');
    const fila2 = [...celda].find((c) => c.textContent?.includes('sin aplicación'))!;
    dobleClic(fila2);
    dobleClic(fila2);
    await asentar(m.f);
    expect(
      capa().querySelectorAll('ui-dialogo, [role="dialog"], [role="alertdialog"]'),
    ).toHaveLength(1);
    expect(m.entrada.hay()).toBe(false);
    await pulsar(m, capa(), 'Agregar sin aplicación');
    expect(m.entrada.lineas()).toHaveLength(1);
  });

  it('BR-AUT-007: una parte sin aplicación entra solo con confirmación', async () => {
    const m = await conVehiculo();
    const nombre = 'Agregar Pieza de prueba sin aplicación a la cotización';
    await pulsar(m, m.el, nombre);
    expect(capa().textContent).toContain('no tiene aplicación para');
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, capa(), 'Cancelar');
    expect(m.entrada.hay()).toBe(false);
    await pulsar(m, m.el, nombre);
    await pulsar(m, capa(), 'Agregar sin aplicación');
    expect(m.entrada.lineas()).toHaveLength(1);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
  });

  it('un segundo vehículo no reemplaza al primero sin preguntar', async () => {
    const m = await conVehiculo([RES_APLICA]);
    m.entrada.agregar(PREVIA, OTRO);
    await pulsar(m, m.el, AGREGAR);
    expect(capa().textContent).toContain('Otro vehículo');
    await pulsar(m, capa(), 'Cancelar');
    expect(m.entrada.lineas()).toEqual([PREVIA]);
    expect(m.entrada.contexto()).toEqual(OTRO);
    await pulsar(m, m.el, AGREGAR);
    await pulsar(m, capa(), 'Cambiar el vehículo');
    expect(m.entrada.lineas()).toHaveLength(2);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
  });

  it('sin vehículo la parte pasa sin contexto', async () => {
    const m = await mostrador();
    await escribirBusqueda(m, 'pieza');
    peticion(m.ctl, 'busqueda', { q: 'pieza' }).flush(respuestaDeBusqueda([RES_SIN_VEHICULO]));
    await asentar(m.f);
    await pulsar(m, m.el, 'Agregar Pieza de prueba sin vehículo a la cotización');
    expect(m.entrada.lineas()).toHaveLength(1);
    expect(m.entrada.contexto()).toBeNull();
  });

  it('BR-AUT-008: un renglón de la consulta anterior toma el vehículo de esa consulta, no el de ahora', async () => {
    const m = await mostrador();
    // El renglón que se pulsó pertenece a la última consulta respondida, aunque la pantalla ya tenga otro vehículo.
    const agregar = (r: object) =>
      (
        m.f.componentInstance as unknown as { agregarACotizacion(x: object): void }
      ).agregarACotizacion(r);
    await escribirBusqueda(m, 'pieza');
    peticion(m.ctl, 'busqueda', { q: 'pieza' }).flush(respuestaDeBusqueda([RES_SIN_VEHICULO]));
    await asentar(m.f);
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    await asentar(m.f);
    const nueva = peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' });
    agregar(RES_SIN_VEHICULO);
    await asentar(m.f);
    expect(m.entrada.lineas()).toHaveLength(1);
    expect(m.entrada.contexto()).toBeNull();
    nueva.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    // Y al revés: se quita el vehículo y la respuesta sin él aún no llega.
    await pulsar(m, m.el, 'Quitar vehículo');
    peticion(m.ctl, 'busqueda', { q: 'pieza' });
    agregar(RES_APLICA);
    await asentar(m.f);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
  });

  it('al cambiar de motor viaja la configuración elegida, no la anterior', async () => {
    const m = await mostrador();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    await asentar(m.f);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      {
        codigo: 'aut.configuracion.motor_requerido',
        motores: [{ configuracionId: 'cf-2', motor: 'Motor de prueba 2.0' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Motor del vehículo', 'Motor de prueba 2.0');
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-2' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    await pulsar(m, m.el, AGREGAR);
    expect(m.entrada.contexto()).toMatchObject({ id: 'cf-2' });
    expect(m.entrada.contexto()?.texto).toContain('motor Motor de prueba 2.0');
  });

  async function partesPorVehiculo() {
    const s = await sesion();
    const f = TestBed.createComponent(NavegacionPorVehiculo);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const m = { ...s, f, el };
    const marca = { id: 'm-1', clave: 'MA', nombre: 'Marca de prueba', origen: 'empresa' };
    peticion(m.ctl, 'vehiculos/marcas').flush(pagina([marca], 200));
    await asentar(f);
    await elegirOpcion(() => asentar(f), el, 'Marca', 'Marca de prueba');
    peticion(m.ctl, 'vehiculos/modelos').flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo de prueba', origen: 'empresa' }], 200),
    );
    await asentar(f);
    await elegirOpcion(() => asentar(f), el, 'Modelo', 'Modelo de prueba');
    const config = {
      id: 'cf-1',
      modeloId: 'mo-1',
      anio: 2020,
      motor: 'Motor de prueba 1.0',
      region: 'MX',
      origen: 'empresa',
    };
    peticion(m.ctl, 'vehiculos/configuraciones').flush(pagina([config], 200));
    await asentar(f);
    await elegirOpcion(() => asentar(f), el, 'Año', '2020');
    peticion(m.ctl, 'vehiculos/configuraciones', { anio: '2020' }).flush(pagina([config], 200));
    await asentar(f);
    await elegirOpcion(() => asentar(f), el, 'Motor', 'Motor de prueba 1.0');
    peticion(m.ctl, 'tipos-parte').flush(pagina([], 200));
    await asentar(f);
    (el.querySelector('[data-todas]') as HTMLElement).click();
    await asentar(f);
    peticion(m.ctl, 'configuraciones/cf-1/partes').flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(f);
    return m;
  }

  it('desde partes por vehículo entra con su vehículo', async () => {
    const m = await partesPorVehiculo();
    await pulsar(m, m.el, AGREGAR);
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
  });

  it('BR-AUT-008: en partes por vehículo, un renglón de la consulta anterior toma el vehículo de esa consulta', async () => {
    const m = await partesPorVehiculo();
    // Ya hay otro motor elegido y su respuesta no llega: el renglón pulsado sigue siendo de la consulta anterior.
    const pantalla = m.f.componentInstance as unknown as {
      vehiculo: { (): object; set(v: object): void };
      cargarPartes(): Promise<void>;
      agregarACotizacion(x: object): void;
    };
    pantalla.vehiculo.set({ ...pantalla.vehiculo(), configuracionId: 'cf-2' });
    void pantalla.cargarPartes();
    await new Promise((r) => setTimeout(r));
    const nueva = peticion(m.ctl, 'configuraciones/cf-2/partes');
    pantalla.agregarACotizacion(RES_APLICA);
    await new Promise((r) => setTimeout(r));
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
    nueva.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
  });

  async function ficha(datos: Partial<DatosDeFicha>) {
    const s = await sesion();
    const f = TestBed.createComponent(BarraVacia);
    TestBed.inject(SuperposicionServicio).abrirPanel(FichaDeParte, {
      titulo: 'Ficha de la parte',
      datos: { conceptoId: 'k-1', configuracionId: null, listaPrecioId: null, ...datos },
    });
    await asentar(f);
    peticion(s.ctl, 'partes/k-1/ficha').flush({ ...FICHA_A, compatibilidad: { estado: 'aplica' } });
    await asentar(f);
    return { ...s, f };
  }

  it('la ficha abierta con vehículo agrega la parte con contexto', async () => {
    const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
    await pulsar(m, capa().querySelector('[data-ficha]')!, 'Agregar a la cotización');
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
    expect(m.entrada.lineas()[0]?.conceptoId).toBe('k-1');
  });

  it('una alternativa se evalúa contra el vehículo antes de juntarla: sin aplicación pide confirmación', async () => {
    const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
    await pulsar(m, capa(), 'Agregar COD-V2 a la cotización');
    peticion(m.ctl, 'partes/k-2/ficha', { configuracionId: 'cf-1' }).flush({
      ...FICHA_A,
      compatibilidad: { estado: 'sinAplicacion' },
    });
    await asentar(m.f);
    expect(m.entrada.hay()).toBe(false);
    await pulsar(m, capa(), 'Agregar sin aplicación');
    expect(m.entrada.lineas()[0]?.conceptoId).toBe('k-2');
    expect(m.entrada.contexto()).toEqual(CONTEXTO);
  });

  it.each([
    ['compatible', 'aplica'],
    ['sin aplicación', 'sinAplicacion'],
  ])(
    'IT-230: si entra otra persona mientras se pide la ficha de la alternativa (%s), no se junta a su nombre',
    async (_c, estado) => {
      const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
      await pulsar(m, capa(), 'Agregar COD-V2 a la cotización');
      const pendiente = peticion(m.ctl, 'partes/k-2/ficha', { configuracionId: 'cf-1' });
      (
        TestBed.inject(SesionServicio) as unknown as { _usuario: { set(v: string): void } }
      )._usuario.set('otra-persona');
      pendiente.flush({ ...FICHA_A, compatibilidad: { estado } });
      await asentar(m.f);
      expect(m.entrada.hay()).toBe(false);
      expect(capa().textContent).not.toContain('Agregar sin aplicación');
    },
  );

  it('si no se puede evaluar la alternativa, no se agrega y se dice', async () => {
    const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
    await pulsar(m, capa(), 'Agregar COD-V2 a la cotización');
    peticion(m.ctl, 'partes/k-2/ficha').flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.entrada.hay()).toBe(false);
    expect(capa().querySelector('[data-error-al-agregar]')).not.toBeNull();
  });

  it('IT-748: doble clic en la fila de la alternativa = su botón; dos seguidos piden la ficha una sola vez', async () => {
    const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
    const fila = capa().querySelector('[data-alternativa] td')!;
    const doble = () => fila.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    doble();
    doble();
    const q = peticion(m.ctl, 'partes/k-2/ficha', { configuracionId: 'cf-1' });
    q.flush({ ...FICHA_A, compatibilidad: { estado: 'aplica' } });
    await asentar(m.f);
    expect(m.entrada.lineas()).toHaveLength(1);
    expect(m.entrada.lineas()[0]?.conceptoId).toBe('k-2');
  });

  it('IT-748: doble clic sobre el botón de la alternativa no agrega por la fila', async () => {
    const m = await ficha({ configuracionId: 'cf-1', vehiculo: VEHICULO });
    const b = boton(capa(), 'Agregar COD-V2 a la cotización')!;
    b.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.includes('partes/k-2/ficha'));
    expect(m.entrada.hay()).toBe(false);
  });

  it('desde la ficha sin vehículo pasa sin contexto, sin pedir nada más', async () => {
    const m = await ficha({});
    await pulsar(m, capa(), 'Agregar COD-V2 a la cotización');
    expect(m.entrada.lineas()).toHaveLength(1);
    expect(m.entrada.contexto()).toBeNull();
  });

  it.each([
    ['la bandera `venPos` apagada', { aut: true, cotizaciones: true }, CON_COTIZAR],
    ['la bandera `cotizaciones` apagada', { aut: true, venPos: true }, CON_COTIZAR],
    ['sin el permiso', ENCENDIDAS, PERMISOS_BUSQUEDA],
  ])('con %s no hay acción ni cambio visible', async (_c, banderas, p) => {
    const m = await mostrador(banderas, p);
    await escribirBusqueda(m, 'pieza');
    peticion(m.ctl, 'busqueda').flush(respuestaDeBusqueda([RES_SIN_VEHICULO]));
    m.entrada.agregar(PREVIA, null);
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('Agregar');
    expect(m.el.querySelector('[data-barra-de-pase]')).toBeNull();
  });
});
