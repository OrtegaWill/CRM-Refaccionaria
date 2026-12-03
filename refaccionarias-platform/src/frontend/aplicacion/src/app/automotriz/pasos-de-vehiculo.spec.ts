import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { CONFIG_A, CONFIG_B, CONFIG_SIN_MOTOR, configurarAut, peticion } from '../../pruebas/aut';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { PasosDeVehiculo, VehiculoElegido } from './pasos-de-vehiculo';

const MARCAS = [
  { id: 'm-1', clave: 'M1', nombre: 'Marca uno', origen: 'empresa' },
  { id: 'm-2', clave: 'M2', nombre: 'Marca dos', origen: 'empresa' },
];

async function montar() {
  const ctl = configurarAut();
  await conSesion(ctl, permisos('cat.producto.consultar'));
  const f = TestBed.createComponent(PasosDeVehiculo);
  const elegidas: VehiculoElegido[] = [];
  f.componentInstance.elegida.subscribe((v) => elegidas.push(v));
  f.detectChanges();
  peticion(ctl, 'vehiculos/marcas', { pagina: '1', tamano: '200' }).flush(pagina(MARCAS, 200));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, elegidas };
}

describe('Pasos del vehículo (IT-032; SPEC-AUT-001 §5.1, BR-AUT-002)', () => {
  afterEach(limpiar);

  it('cada paso espera al anterior: sin marca no hay modelo, sin año no hay motor', async () => {
    const m = await montar();
    const combos = Array.from(m.el.querySelectorAll<HTMLElement>('[role="combobox"]'));
    const apagado = (c: HTMLElement) =>
      c.hasAttribute('disabled') || c.getAttribute('aria-disabled') === 'true';
    expect(combos.map(apagado)).toEqual([false, true, true, true]);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('el motor se elige siempre: con una sola configuración no se escoge por la persona', async () => {
    const m = await montar();
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca uno');
    peticion(m.ctl, 'vehiculos/modelos', { marcaId: 'm-1' }).flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo uno', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Modelo', 'Modelo uno');
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1' }).flush(
      pagina([CONFIG_A], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Año', '2020');
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', anio: '2020' }).flush(
      pagina([CONFIG_A], 200),
    );
    await asentar(m.f);
    expect(m.elegidas).toEqual([]);
    await elegirOpcion(() => asentar(m.f), m.el, 'Motor', 'Motor de prueba 1.0');
    expect(m.elegidas).toEqual([
      {
        configuracionId: 'cf-1',
        marca: 'Marca uno',
        modelo: 'Modelo uno',
        anio: 2020,
        motor: 'Motor de prueba 1.0',
      },
    ]);
  });

  it('BR-AUT-002: con modelo y año elegidos y varios motores, pide el motor y no emite vehículo', async () => {
    const m = await montar();
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca uno');
    peticion(m.ctl, 'vehiculos/modelos', { marcaId: 'm-1' }).flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo uno', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Modelo', 'Modelo uno');
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1' }).flush(
      pagina([CONFIG_A, CONFIG_B], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Año', '2020');
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', anio: '2020' }).flush(
      pagina([CONFIG_A, CONFIG_B], 200),
    );
    await asentar(m.f);
    expect(m.elegidas).toEqual([]);
    await elegirOpcion(() => asentar(m.f), m.el, 'Motor', 'Motor de prueba 2.0');
    expect(m.elegidas).toHaveLength(1);
    expect(m.elegidas[0]).toMatchObject({ configuracionId: 'cf-2', motor: 'Motor de prueba 2.0' });
  });

  it('una configuración sin motor se dice «sin motor registrado» y no se rellena con otro', async () => {
    const m = await montar();
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca uno');
    peticion(m.ctl, 'vehiculos/modelos').flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo uno', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Modelo', 'Modelo uno');
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1' }).flush(
      pagina([CONFIG_SIN_MOTOR], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Año', '2020');
    peticion(m.ctl, 'vehiculos/configuraciones', { anio: '2020' }).flush(
      pagina([CONFIG_SIN_MOTOR], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Motor', 'Sin motor registrado');
    expect(m.elegidas[0]).toMatchObject({ configuracionId: 'cf-3', motor: null });
  });

  it('una respuesta vieja de modelos no pisa a la de la marca elegida después', async () => {
    const m = await montar();
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca uno');
    const vieja = peticion(m.ctl, 'vehiculos/modelos', { marcaId: 'm-1' });
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca dos');
    const nueva = peticion(m.ctl, 'vehiculos/modelos', { marcaId: 'm-2' });
    nueva.flush(
      pagina([{ id: 'mo-2', marcaId: 'm-2', nombre: 'Modelo de la dos', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    vieja.flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo de la uno', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    const combo = Array.from(m.el.querySelectorAll('ui-selector')).find((s) =>
      (s.textContent ?? '').includes('Modelo'),
    ) as HTMLElement;
    (combo.querySelector('[role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    const opciones = Array.from(
      document.querySelectorAll('.cdk-overlay-container [role="option"]'),
    ).map((o) => o.textContent?.trim());
    expect(opciones).toEqual(['Modelo de la dos']);
  });

  it('DEC-130: con más de 200 configuraciones del modelo se piden todas las páginas y no se pierden años', async () => {
    const m = await montar();
    await elegirOpcion(() => asentar(m.f), m.el, 'Marca', 'Marca uno');
    peticion(m.ctl, 'vehiculos/modelos').flush(
      pagina([{ id: 'mo-1', marcaId: 'm-1', nombre: 'Modelo uno', origen: 'empresa' }], 200),
    );
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Modelo', 'Modelo uno');
    const lote = (desde: number, n: number) =>
      Array.from({ length: n }, (_, i) => ({
        ...CONFIG_A,
        id: `c-${desde + i}`,
        anio: 1990 + Math.floor((desde + i) / 10),
      }));
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', pagina: '1' }).flush({
      datos: lote(0, 200),
      pagina: 1,
      tamano: 200,
      total: 450,
    });
    await asentar(m.f);
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', pagina: '2' }).flush({
      datos: lote(200, 200),
      pagina: 2,
      tamano: 200,
      total: 450,
    });
    await asentar(m.f);
    peticion(m.ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', pagina: '3' }).flush({
      datos: lote(400, 50),
      pagina: 3,
      tamano: 200,
      total: 450,
    });
    await asentar(m.f);
    // El año más alto solo está en la tercera página (1990 + 44 = 2034).
    const combo = Array.from(m.el.querySelectorAll('ui-selector')).find((s) =>
      (s.textContent ?? '').includes('Año'),
    ) as HTMLElement;
    (combo.querySelector('[role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    const anios = Array.from(
      document.querySelectorAll('.cdk-overlay-container [role="option"]'),
    ).map((o) => o.textContent?.trim());
    expect(anios).toContain('2034');
    expect(anios).toContain('1990');
  });
});
