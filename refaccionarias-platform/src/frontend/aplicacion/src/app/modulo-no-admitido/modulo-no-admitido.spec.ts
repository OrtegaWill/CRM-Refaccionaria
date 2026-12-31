import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, configurar, limpiar } from '../../pruebas/aplicacion';
import { PantallaPendiente } from '../pantalla-pendiente/pantalla-pendiente';
import { ModuloNoAdmitido } from './modulo-no-admitido';

async function ir(url: string) {
  configurar([
    { path: '', component: PantallaPendiente, data: { titulo: 'Inicio' } },
    { path: 'modulo-no-admitido', component: ModuloNoAdmitido },
  ]);
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  await asentar(h.fixture);
  return h;
}

const texto = (h: RouterTestingHarness) =>
  (h.fixture.nativeElement as HTMLElement).textContent ?? '';

describe('Módulo no admitido (IT-996, IT-029, BR-SYN-003)', () => {
  afterEach(() => {
    limpiar();
    TestBed.resetTestingModule();
  });

  it('IT-996: con una sección conocida el título y el aviso llevan su nombre', async () => {
    const h = await ir('/modulo-no-admitido?seccion=compras');
    expect(texto(h)).toContain('Compras');
    expect(texto(h)).toContain('Esta PC no abre Compras');
  });

  it('IT-996: sin sección dice «Módulo no disponible» y «Esta PC no abre ese módulo»', async () => {
    const h = await ir('/modulo-no-admitido');
    expect(texto(h)).toContain('Módulo no disponible');
    expect(texto(h)).toContain('Esta PC no abre ese módulo');
  });

  it('IT-996: con una sección desconocida se usa el texto sin nombre', async () => {
    const h = await ir('/modulo-no-admitido?seccion=no-existe');
    expect(texto(h)).toContain('Módulo no disponible');
    expect(texto(h)).toContain('Esta PC no abre ese módulo');
  });

  it('IT-996: «Volver al inicio» navega a /', async () => {
    const h = await ir('/modulo-no-admitido?seccion=compras');
    boton(h.fixture.nativeElement as HTMLElement, 'Volver al inicio')?.click();
    await asentar(h.fixture);
    expect(TestBed.inject(Router).url).toBe('/');
  });

  it('IT-996: la pantalla no tiene violaciones de accesibilidad (axe)', async () => {
    const h = await ir('/modulo-no-admitido?seccion=compras');
    expect(await violacionesAxe(h.fixture.nativeElement as HTMLElement)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    const sin = await ir('/modulo-no-admitido');
    expect(await violacionesAxe(sin.fixture.nativeElement as HTMLElement)).toEqual([]);
  });
});
