import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { ANA, configurarConRuta, permisos } from '../../pruebas/ter-cat';
import { TerceroFicha } from '../terceros/tercero-ficha';

// IT-061, parte 2 (SPEC-CRM-001 §6.1, punto 10): la pestaña «Seguimiento» de la ficha del tercero.
const T = `${API}/ter/terceros/t-1`;
const CLASIF = `${API}/ter/clasificaciones?pagina=1&tamano=200`;
const VACIA = { datos: [], pagina: 1, tamano: 20, total: 0 };

async function montar(opciones: { crm: boolean; permisos: string[]; modulos?: string[] }) {
  const ctl = configurarConRuta('t-1', { banderas: { crm: opciones.crm } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
    permisos: permisos(...opciones.permisos),
    ...(opciones.modulos ? { modulosDeLaPc: opciones.modulos } : {}),
  });
  await Promise.resolve();
  const f = TestBed.createComponent(TerceroFicha);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(T).flush(ANA);
  ctl.expectOne(CLASIF).flush({ datos: [], pagina: 1, tamano: 200, total: 0 });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const BASE = ['ter.tercero.consultar'];

describe('Pestaña «Seguimiento» en la ficha del tercero (IT-061, parte 2)', () => {
  afterEach(limpiar);

  it('bandera apagada: no hay pestaña ni una petición a /crm, aunque tenga el permiso', async () => {
    const m = await montar({ crm: false, permisos: [...BASE, 'crm.actividad.registrar'] });
    expect(boton(m.el, 'Seguimiento')).toBeNull();
    m.ctl.expectNone((r) => r.url.includes('/crm'));
  });

  it('encendida y sin permiso de CRM: no hay pestaña', async () => {
    const m = await montar({ crm: true, permisos: BASE });
    expect(boton(m.el, 'Seguimiento')).toBeNull();
    m.ctl.expectNone((r) => r.url.includes('/crm'));
  });

  it('encendida, con permiso pero con el módulo no admitido en esta PC: no hay pestaña', async () => {
    const m = await montar({
      crm: true,
      permisos: [...BASE, 'crm.actividad.registrar'],
      modulos: ['ter'],
    });
    expect(boton(m.el, 'Seguimiento')).toBeNull();
    m.ctl.expectNone((r) => r.url.includes('/crm'));
  });

  it('encendida y con permiso: la pestaña existe, es alcanzable con el teclado y pide solo lo de ese tercero', async () => {
    const m = await montar({ crm: true, permisos: [...BASE, 'crm.actividad.consultar_todas'] });
    m.ctl.expectNone((r) => r.url.includes('/crm'));
    const pestana = boton(m.el, 'Seguimiento') as HTMLElement;
    expect(pestana.getAttribute('role')).toBe('tab');
    pestana.focus();
    expect(document.activeElement).toBe(pestana);
    pestana.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/crm/interacciones?pagina=1&tamano=20&terceroId=t-1`).flush(VACIA);
    await asentar(m.f);
    expect(m.el.textContent).toContain('Todavía no hay seguimiento con este cliente.');
    // Solo consulta: no hay «Registrar».
    expect(boton(m.el, 'Registrar')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
