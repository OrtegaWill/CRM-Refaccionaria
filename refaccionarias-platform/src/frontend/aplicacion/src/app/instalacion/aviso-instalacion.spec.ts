import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { SesionServicio } from '@nucleo';
import {
  API,
  asentar,
  conSesion,
  configurar,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { AvisoInstalacion } from './aviso-instalacion';

const URL = `${API}/core/instalacion`;
const ADMIN = [{ permiso: 'core.sucursal.administrar', limite: null }];
const SIN = [{ permiso: 'inv.existencia.consultar', limite: null }];

async function montar(
  permisos: readonly { permiso: string; limite: unknown }[],
  respuesta: object,
  estado = 200,
) {
  const ctl = configurar([]);
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(AvisoInstalacion);
  f.detectChanges();
  await asentar(f);
  const peticiones = ctl.match(URL);
  expect(peticiones.length).toBe(1);
  expect(peticiones[0].request.method).toBe('GET');
  peticiones[0].flush(respuesta, { status: estado, statusText: 'x' });
  await asentar(f);
  return { f, el: f.nativeElement as HTMLElement };
}

describe('Aviso de instalación en la barra (IT-490; DEC-257 y DEC-258)', () => {
  afterEach(() => limpiar());

  it('AC-IT-490-01: tipo demo muestra «Base de demostración» a quien no administra', async () => {
    const { el } = await montar(SIN, { tipo: 'demo', catalogos: 'no_solicitados' });
    expect(el.querySelector('[data-aviso-demo]')?.textContent).toContain('Base de demostración');
    expect(el.querySelector('[data-aviso-sat]')).toBeNull();
  });

  it('AC-IT-490-02: tipo productiva no muestra el aviso de demostración', async () => {
    const { el } = await montar(ADMIN, { tipo: 'productiva', catalogos: 'cargados' });
    expect(el.querySelector('[data-aviso-demo]')).toBeNull();
    expect(el.querySelector('[data-aviso-sat]')).toBeNull();
  });

  it('AC-IT-490-03: catálogos pendientes se avisa solo con core.sucursal.administrar', async () => {
    const con = await montar(ADMIN, { tipo: 'productiva', catalogos: 'pendientes' });
    expect(con.el.querySelector('[data-aviso-sat]')?.textContent).toContain(
      'Catálogos SAT pendientes',
    );
    expect(await violacionesAxe(con.el)).toEqual([]);
    TestBed.resetTestingModule();
    const sin = await montar(SIN, { tipo: 'productiva', catalogos: 'pendientes' });
    expect(sin.el.querySelector('[data-aviso-sat]')).toBeNull();
  });

  it('AC-IT-490-04: demo y pendientes a la vez muestran ambos al administrador', async () => {
    const { el } = await montar(ADMIN, { tipo: 'demo', catalogos: 'pendientes' });
    expect(el.querySelector('[data-aviso-demo]')).not.toBeNull();
    expect(el.querySelector('[data-aviso-sat]')).not.toBeNull();
  });

  it('AC-IT-490-05: una falla de la lectura no muestra nada ni rompe', async () => {
    const { el } = await montar(ADMIN, { codigo: 'core.error' }, 500);
    expect(el.querySelector('[data-aviso-demo]')).toBeNull();
    expect(el.querySelector('[data-aviso-sat]')).toBeNull();
  });

  it('AC-IT-490-06: una respuesta sin la forma del contrato no muestra nada', async () => {
    const { el } = await montar(ADMIN, { tipo: 'otra' });
    expect(el.children.length).toBe(0);
  });

  it('AC-IT-490-07: con el cambio de contraseña pendiente no se pide nada; al terminar, se pide una vez', async () => {
    const ctl = configurar([]);
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'provisional');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    responderPermisos(ctl, ADMIN);
    const f = TestBed.createComponent(AvisoInstalacion);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(URL);
    const q = TestBed.inject(SesionServicio).cambiarContrasena('provisional', 'abcd-1234-xyz');
    ctl.expectOne(`${API}/core/sesiones/contrasena`).flush(null, { status: 204, statusText: 'x' });
    await q;
    await asentar(f);
    ctl.expectOne(URL).flush({ tipo: 'demo', catalogos: 'no_solicitados' });
  });

  it('AC-IT-490-08: con los permisos aún sin responder no se pide nada', async () => {
    const ctl = configurar([]);
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    const f = TestBed.createComponent(AvisoInstalacion);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(URL);
    responderPermisos(ctl, ADMIN);
    await asentar(f);
    ctl.expectOne(URL).flush({ tipo: 'productiva', catalogos: 'cargados' });
  });
});
