import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { EstadoDeLicencia } from '../administracion/licencia/estado-de-licencia';
import { FranjaDeLicencia } from './franja-de-licencia';

const RUTA = `${API}/core/licencia`;
const conAvisos = (...mensajes: string[]) => ({
  estado: 'activa',
  numero: 1,
  organizacion: 'org',
  derechos: [],
  avisos: mensajes.map((mensaje) => ({ codigo: 'licencia.derecho_vencido', mensaje })),
  reloj: {},
  contacto: null,
});

async function montar(permiso = 'core.parametro.editar', core002 = true) {
  const ctl = configurar([], { banderas: { core002 } });
  await conSesion(ctl, [{ permiso, limite: null }]);
  const f = TestBed.createComponent(FranjaDeLicencia);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Franja de licencia (IT-630; SPEC-SYN-004 §7)', () => {
  afterEach(limpiar);

  it('con permiso y avisos muestra el mensaje y el enlace; una sola petición', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(RUTA).flush(conAvisos('Venció el derecho ficticio. https://ejemplo.invalid'));
    await asentar(f);
    expect(el.textContent).toContain('Venció el derecho ficticio.');
    const enlaces = el.querySelectorAll('a');
    expect(enlaces).toHaveLength(1);
    expect(enlaces[0].getAttribute('href')).toBe('/administracion/licencia');
    expect(await violacionesAxe(el)).toEqual([]);
    ctl.expectNone(RUTA);
  });

  it('sin core.parametro.editar no hay petición ni franja', async () => {
    const { f, ctl, el } = await montar('core.modulo.habilitar');
    await asentar(f);
    ctl.expectNone(RUTA);
    // Aunque queden avisos de antes en memoria, sin permiso no se ven.
    TestBed.inject(EstadoDeLicencia).poner(conAvisos('Aviso de otra persona') as never);
    await asentar(f);
    expect(el.textContent?.trim()).toBe('');
  });

  it('con la bandera apagada no hay petición', async () => {
    const { ctl } = await montar('core.parametro.editar', false);
    ctl.expectNone(RUTA);
  });

  it('D3: sin avisos no hay franja', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(RUTA).flush(conAvisos());
    await asentar(f);
    expect(el.querySelector('[data-franja-licencia]')).toBeNull();
  });

  it('D2: si la consulta falla, la franja no aparece', async () => {
    const { f, ctl, el } = await montar();
    ctl.expectOne(RUTA).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(el.textContent?.trim()).toBe('');
  });

  it('tras instalar, una respuesta vieja que llega tarde no repone los avisos anteriores', async () => {
    const { f, ctl, el } = await montar();
    const vieja = ctl.expectOne(RUTA);
    TestBed.inject(EstadoDeLicencia).poner(conAvisos() as never);
    vieja.flush(conAvisos('Aviso anterior'));
    await asentar(f);
    expect(el.textContent).not.toContain('Aviso anterior');
  });
});
