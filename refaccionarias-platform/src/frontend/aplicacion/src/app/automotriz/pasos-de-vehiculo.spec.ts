import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { CONFIG_A, CONFIG_SIN_MOTOR, configurarAut, peticion } from '../../pruebas/aut';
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
});
