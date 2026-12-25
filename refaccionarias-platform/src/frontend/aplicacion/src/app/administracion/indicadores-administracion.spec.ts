import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  conSesion,
  conSesionConPc,
  configurar,
  configurarConPc,
  identidadDePrueba,
  limpiar,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { IndicadoresAdministracion } from './indicadores-administracion';

/** Indicadores de Administración (diseño 2026-12): solo lo que el servidor ya cuenta, con permiso y bandera. */
const USUARIOS = `${API}/core/usuarios`;
const PCS = `${API}/syn/dispositivos`;
const AUTORIZACIONES = `${API}/core/autorizaciones`;
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llegan(ctl: HttpTestingController, url: string) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match((r) => r.url === url);
    if (m.length) return m[0];
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(banderas: Record<string, boolean>, nombres: string[]) {
  const ctl = configurar([], { banderas });
  await conSesion(ctl, permisos(...nombres));
  return crear(ctl);
}

/** Con PC con par de claves (bandera `pcConParDeClaves`): la sesión se abre desde una PC registrada. */
async function montarConPc(nombres: string[]) {
  vi.stubGlobal('isSecureContext', true);
  const { ctl } = await configurarConPc(await identidadDePrueba('pc-propia'));
  await conSesionConPc(ctl, permisos(...nombres));
  return crear(ctl);
}

function crear(ctl: HttpTestingController) {
  const f = TestBed.createComponent(IndicadoresAdministracion);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores de Administración, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-administracion').forEach((e) => e.remove());
  });

  it('usuarios activos y autorizaciones pendientes, cada uno con su consulta', async () => {
    const m = await montar({ core002: true }, ['core.usuario.administrar', 'inv.ajuste.autorizar']);
    const u = await llegan(m.ctl, USUARIOS);
    expect(u.request.params.get('estado')).toBe('activo');
    expect(u.request.params.get('tamano')).toBe('1');
    u.flush(lista(17));
    const a = await llegan(m.ctl, AUTORIZACIONES);
    expect(a.request.params.get('estado')).toBe('pendiente');
    a.flush(lista(2));
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['usuarios', 'autorizaciones']);
    expect(m.el.querySelector('[data-indicador="usuarios"]')?.textContent).toContain('17');
    expect(m.el.querySelector('[data-indicador="autorizaciones"]')?.textContent).toContain(
      'esperan tu decisión',
    );
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin banderas ni permisos de PCs y autorizaciones, solo usuarios', async () => {
    const m = await montar({}, ['core.usuario.administrar', 'inv.ajuste.autorizar']);
    (await llegan(m.ctl, USUARIOS)).flush(lista(1));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === PCS || r.url === AUTORIZACIONES);
    expect(m.el.querySelector('[data-indicador="usuarios"]')?.textContent).toContain(
      'puede entrar al sistema',
    );
  });

  it('si una consulta falla, ese indicador no se pinta y no hay aviso', async () => {
    const m = await montar({}, ['core.usuario.administrar']);
    (await llegan(m.ctl, USUARIOS)).flush({}, { status: 500, statusText: 'Error' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-indicadores-administracion]')).toBeNull();
  });

  it('con PCs con par de claves: cuenta las PCs activas', async () => {
    const m = await montarConPc(['syn.dispositivo.administrar']);
    const p = await llegan(m.ctl, PCS);
    expect(p.request.params.get('estado')).toBe('activa');
    p.flush(lista(6));
    await asentar(m.f);
    expect(m.el.querySelector('[data-indicador="pcs"]')?.textContent).toContain('6');
  });
});
