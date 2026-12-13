import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { CRM, PENDIENTES, REGISTRAR, TODAS, configurarCrm, permisosCrm } from './ayudas-de-prueba';
import { MisPendientes } from './mis-pendientes';

async function montar(permisos = permisosCrm(REGISTRAR)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(MisPendientes);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Mis pendientes (IT-061; SPEC-CRM-001 §6.1, ruta 11; P20)', () => {
  afterEach(() => limpiar());

  it('muestra los tres números, las primeras tareas y las cotizaciones por vencer', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    expect(m.el.querySelector('[data-vencidas]')?.textContent).toBe('2');
    expect(m.el.querySelector('[data-hoy]')?.textContent).toBe('1');
    expect(m.el.querySelector('[data-por-vencer]')?.textContent).toBe('4');
    expect(m.el.textContent).toContain('Llamar para confirmar el pedido');
    expect(m.el.textContent).toContain('Cotizaciones por vencer: 3.');
    expect(m.el.querySelector('[data-documento] a')?.getAttribute('href')).toBe(
      '/seguimiento/cotizaciones?tipo=ven.cotizacion',
    );
    expect(m.el.querySelector('[data-equipo]')).toBeNull();
  });

  it('en una PC cuyo tipo no admite CRM no aparece ni pide nada', async () => {
    const ctl = configurarCrm();
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    ctl
      .expectOne(`${API}/core/sesiones/permisos`)
      .flush({ permisos: permisosCrm(REGISTRAR), modulosDeLaPc: ['ter'] });
    const f = TestBed.createComponent(MisPendientes);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('section')).toBeNull();
    ctl.expectNone(`${CRM}/pendientes`);
  });

  it('IT-319, BR-CORE-003: con el cambio de contraseña obligatorio no pide los pendientes; al cambiarla, sí', async () => {
    const ctl = configurarCrm();
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'provisional');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisosCrm(REGISTRAR) });
    const f = TestBed.createComponent(MisPendientes);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(`${CRM}/pendientes`);
    const cambio = sesion.cambiarContrasena('provisional', 'abcd');
    ctl
      .expectOne(`${API}/core/sesiones/contrasena`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await cambio;
    await asentar(f);
    ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
  });

  it('con `equipo` agrega «El equipo tiene N vencidas»', async () => {
    const m = await montar(permisosCrm(REGISTRAR, TODAS));
    m.ctl
      .expectOne(`${CRM}/pendientes`)
      .flush({ ...PENDIENTES, equipo: { vencidas: 5, sinResponsable: 1 } });
    await asentar(m.f);
    expect(m.el.querySelector('[data-equipo]')?.textContent).toContain(
      'El equipo tiene 5 vencidas.',
    );
  });

  it('sin tareas: «No tiene tareas pendientes.»', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush({ ...PENDIENTES, primeras: [] });
    await asentar(m.f);
    expect(m.el.textContent).toContain('No tiene tareas pendientes.');
  });

  it('error: aviso con «Reintentar» y nunca ceros', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-vencidas]')).toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    expect(m.el.querySelector('[data-vencidas]')?.textContent).toBe('2');
  });

  it('sin permiso de CRM no se pinta nada ni se consulta', async () => {
    const m = await montar(permisosCrm('ter.tercero.consultar'));
    expect(m.el.textContent?.trim()).toBe('');
    m.ctl.expectNone(`${CRM}/pendientes`);
  });

  it('la tarea se entrega a quien monte el panel (abrirTarea)', async () => {
    const m = await montar();
    const abierta: unknown[] = [];
    m.f.componentInstance.abrirTarea.subscribe((t) => abierta.push(t));
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    (m.el.querySelector('[data-tarea]') as HTMLElement).click();
    expect(abierta).toHaveLength(1);
  });

  it('axe', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
