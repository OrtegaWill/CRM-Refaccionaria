import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, configurar, limpiar } from '../../pruebas/aplicacion';
import { PantallaPendiente } from './pantalla-pendiente';

async function ir(url: string) {
  configurar([
    { path: '', component: PantallaPendiente, data: { titulo: 'Inicio' } },
    { path: 'taller', component: PantallaPendiente, data: { titulo: 'Taller' } },
  ]);
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  await asentar(h.fixture);
  return (h.fixture.nativeElement as HTMLElement).textContent ?? '';
}

describe('Pantalla pendiente e inicio (IT-035, H5)', () => {
  afterEach(() => {
    limpiar();
    TestBed.resetTestingModule();
  });

  it('H5: el inicio no anuncia entregas futuras: dice cómo empezar', async () => {
    const texto = await ir('/');
    expect(texto).toContain('Inicio');
    expect(texto).not.toContain('entrega posterior');
    expect(texto).not.toContain('llega');
    expect(texto).toContain('menú');
  });

  it('una sección que aún no existe sigue diciendo que llega después', async () => {
    const texto = await ir('/taller');
    expect(texto).toContain('Taller');
    expect(texto).toContain('Esta pantalla llega en una entrega posterior');
  });
});

describe('Pantalla pendiente: accesibilidad (IT-996)', () => {
  afterEach(() => {
    limpiar();
    TestBed.resetTestingModule();
  });

  it('IT-996: el inicio y la sección pendiente no tienen violaciones de accesibilidad (axe)', async () => {
    configurar([
      { path: '', component: PantallaPendiente, data: { titulo: 'Inicio' } },
      { path: 'taller', component: PantallaPendiente, data: { titulo: 'Taller' } },
    ]);
    const inicio = await RouterTestingHarness.create();
    await inicio.navigateByUrl('/');
    await asentar(inicio.fixture);
    expect(await violacionesAxe(inicio.fixture.nativeElement as HTMLElement)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    configurar([
      { path: '', component: PantallaPendiente, data: { titulo: 'Inicio' } },
      { path: 'taller', component: PantallaPendiente, data: { titulo: 'Taller' } },
    ]);
    const pendiente = await RouterTestingHarness.create();
    await pendiente.navigateByUrl('/taller');
    await asentar(pendiente.fixture);
    expect(await violacionesAxe(pendiente.fixture.nativeElement as HTMLElement)).toEqual([]);
  });
});
