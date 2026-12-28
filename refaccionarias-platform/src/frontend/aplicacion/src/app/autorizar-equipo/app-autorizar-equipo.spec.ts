import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { API, asentar, configurarConPc, limpiar } from '../../pruebas/aplicacion';
import { App } from '../app';

/** IT-855: sin sesión, la aplicación muestra «Autorizar equipo» solo en su dirección. */
async function montar(ruta: string, autorizado = false) {
  vi.stubGlobal('isSecureContext', true);
  vi.stubGlobal('indexedDB', {});
  const { ctl } = await configurarConPc(null);
  TestBed.inject(Location).go(ruta);
  const consulta = TestBed.inject(EquipoServicio).consultar();
  const f = TestBed.createComponent(App);
  f.detectChanges();
  ctl.match(`${API}/core/salud`);
  ctl.expectOne(`${API}/syn/equipo`).flush(
    autorizado
      ? {
          autorizado: true,
          dispositivoId: 'eq-9',
          nombre: 'Teléfono 1',
          tipo: 'caja',
          sucursal: { id: 'suc-1', codigo: 'MAT', nombre: 'Matriz' },
        }
      : { autorizado: false, motivo: 'sin-certificado' },
  );
  await consulta;
  await asentar(f);
  await asentar(f);
  return f.nativeElement as HTMLElement;
}

describe('Aplicación en /autorizar-equipo (IT-855)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  it('un equipo sin autorizar ve «Autorizar equipo» y no la activación ni el acceso', async () => {
    const el = await montar('/autorizar-equipo');
    expect(el.querySelector('app-autorizar-equipo')).not.toBeNull();
    expect(el.querySelector('app-activar-pc')).toBeNull();
    expect(el.querySelector('app-inicio-sesion')).toBeNull();
  });

  it('en otra dirección sigue la activación de siempre', async () => {
    const el = await montar('/');
    expect(el.querySelector('app-autorizar-equipo')).toBeNull();
    expect(el.querySelector('app-activar-pc')).not.toBeNull();
  });

  it('un equipo ya autorizado ve el inicio de sesión aunque abra esa dirección', async () => {
    const el = await montar('/autorizar-equipo', true);
    expect(el.querySelector('app-autorizar-equipo')).toBeNull();
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
  });
});
