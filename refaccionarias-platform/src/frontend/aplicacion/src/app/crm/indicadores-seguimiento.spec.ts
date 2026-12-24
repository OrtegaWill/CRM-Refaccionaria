import { TestBed } from '@angular/core/testing';
import { PendientesCrmServicio } from '@nucleo/crm';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { CRM, REGISTRAR, TODAS, configurarCrm, permisosCrm } from './ayudas-de-prueba';
import { IndicadoresSeguimiento } from './indicadores-seguimiento';

/** Indicadores de «Por seguir» y «Mis tareas» (diseño 2026-12): lo que CRM ya da, con el permiso de cada lista. */
const PENDIENTES = {
  fecha: '2026-12-23',
  vencidas: 2,
  paraHoy: 3,
  porVencer: 1,
  primeras: [],
  documentos: [{ tipo: 'ven.cotizacion', titulo: 'Cotizaciones', porVencer: 4 }],
};

async function montar(permisos: ReturnType<typeof permisosCrm>, pendientes: object | null) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(IndicadoresSeguimiento);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  if (pendientes) {
    const p = TestBed.inject(PendientesCrmServicio);
    const r = p.refrescar();
    ctl.expectOne(`${CRM}/pendientes`).flush(pendientes);
    await r;
  }
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const ids = (el: HTMLElement) =>
  [...el.querySelectorAll('[data-indicador]')].map((e) => e.getAttribute('data-indicador'));

describe('Indicadores de seguimiento, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-seguimiento').forEach((e) => e.remove());
  });

  it('con registrar: los de «Mis pendientes», sin pedirlos otra vez, y sin oportunidades', async () => {
    const m = await montar(permisosCrm(REGISTRAR), PENDIENTES);
    m.ctl.expectNone((r) => r.url === `${CRM}/oportunidades`);
    expect(ids(m.el)).toEqual(['hoy', 'vencidas', 'por-vencer']);
    expect(m.el.querySelector('[data-indicador="hoy"]')?.textContent).toContain('3');
    expect(m.el.querySelector('[data-indicador="por-vencer"]')?.textContent).toContain('4');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con ver todo: también las oportunidades abiertas (una consulta de tamaño 1)', async () => {
    const m = await montar(permisosCrm(REGISTRAR, TODAS), PENDIENTES);
    const q = m.ctl.expectOne((r) => r.url === `${CRM}/oportunidades`);
    expect(q.request.params.get('estado')).toBe('abierta');
    expect(q.request.params.get('tamano')).toBe('1');
    q.flush({ datos: [], pagina: 1, tamano: 1, total: 5 });
    await asentar(m.f);
    expect(ids(m.el)).toEqual(['hoy', 'vencidas', 'por-vencer', 'oportunidades']);
  });

  it('sin datos de pendientes no pinta ceros', async () => {
    const m = await montar(permisosCrm(REGISTRAR), null);
    expect(ids(m.el)).toEqual([]);
  });
});
