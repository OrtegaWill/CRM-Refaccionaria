import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  PERMISOS_DE_ADMINISTRACION,
  asentar,
  boton,
  conSesion,
  configurar,
  limpiar,
} from '../../../pruebas/aplicacion';
import { UsuarioAccesos } from './usuario-accesos';

const URL = `${API}/core/usuarios/u-1/accesos`;
const SUCURSAL = {
  id: 's-1',
  empresaId: 'e-1',
  codigo: 'CEN',
  nombre: 'Centro',
  estado: 'activa' as const,
  version: 1,
};
const ENTRADA = {
  id: 'se-1',
  usuarioId: 'u-1',
  sucursalId: 's-1',
  estado: 'activa',
  motivo: null,
  fecha: '2026-12-05T10:15:00',
  cerradaEn: null,
  dispositivoId: '00000000-0000-0000-0000-0000abcd1234',
};
const CIERRE = {
  ...ENTRADA,
  id: 'se-2',
  estado: 'cerrada',
  motivo: 'cierre_del_usuario',
  fecha: '2026-12-04T09:00:00',
  cerradaEn: '2026-12-04T18:00:00',
};
const RECHAZO = {
  ...ENTRADA,
  id: 'se-3',
  sucursalId: '00000000-0000-0000-0000-00009999aaaa',
  estado: 'rechazada',
  motivo: 'credenciales',
  fecha: '2026-12-03T08:05:00',
  dispositivoId: null,
};
const hoja = (datos: object[], total = datos.length, pagina = 1) => ({
  datos,
  pagina,
  tamano: 20,
  total,
});

async function montar() {
  const ctl = configurar();
  await conSesion(ctl, PERMISOS_DE_ADMINISTRACION);
  const f = TestBed.createComponent(UsuarioAccesos);
  f.componentRef.setInput('usuarioId', 'u-1');
  f.componentRef.setInput('sucursales', [SUCURSAL]);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const filas = (el: HTMLElement) => Array.from(el.querySelectorAll('[data-acceso]'));
const texto = (fila: Element, dato: string) =>
  fila.querySelector(`[data-${dato}]`)?.textContent?.trim();

describe('Historial de accesos (FR-CORE-006; SPEC-CORE-001 §5.1, AC-CORE-09, CP-CORE-66)', () => {
  afterEach(limpiar);

  it('AC-CORE-09: fecha, resultado, motivo en español, sucursal y terminal, en el orden del servidor', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-cargando-accesos]')).not.toBeNull();
    const q = m.ctl.expectOne(`${URL}?pagina=1&tamano=20`);
    expect(q.request.method).toBe('GET');
    q.flush(hoja([ENTRADA, CIERRE, RECHAZO]));
    await asentar(m.f);
    const [a, b, c] = filas(m.el);
    expect(texto(a, 'fecha')).toBe('2026-12-05 10:15');
    expect(a.textContent).toContain('Aceptado, sin cierre registrado');
    expect(texto(a, 'motivo')).toBe('Motivo: —');
    expect(texto(a, 'sucursal')).toBe('Sucursal: CEN · Centro');
    expect(texto(a, 'terminal')).toBe('Terminal: …abcd1234');
    expect(b.textContent).toContain('Aceptado, sesión cerrada');
    expect(texto(b, 'motivo')).toBe('Motivo: La persona cerró la sesión');
    expect(c.textContent).toContain('Rechazado');
    expect(texto(c, 'motivo')).toBe('Motivo: Usuario o contraseña incorrectos');
    expect(texto(c, 'sucursal')).toBe('Sucursal: …9999aaaa');
    expect(texto(c, 'terminal')).toBe('Terminal: —');
    expect((await violacionesAxe(m.el)).length).toBe(0);
  });

  it('un motivo que la pantalla no conoce no se muestra como código interno', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${URL}?pagina=1&tamano=20`)
      .flush(hoja([{ ...RECHAZO, motivo: 'algo_nuevo' }]));
    await asentar(m.f);
    expect(texto(filas(m.el)[0], 'motivo')).toBe('Motivo: Motivo sin descripción');
  });

  it('CP-CORE-66: usuario sin registros: estado vacío, sin paginación', async () => {
    const m = await montar();
    m.ctl.expectOne(`${URL}?pagina=1&tamano=20`).flush(hoja([]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-accesos]')?.textContent).toContain(
      'no tiene accesos registrados',
    );
    expect(m.el.querySelector('[data-siguiente]')).toBeNull();
    expect((await violacionesAxe(m.el)).length).toBe(0);
  });

  it('CP-CORE-66: paginar con teclado; el foco no se pierde al llegar a la última página', async () => {
    const m = await montar();
    m.ctl.expectOne(`${URL}?pagina=1&tamano=20`).flush(hoja([ENTRADA], 21));
    await asentar(m.f);
    expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('Página 1 de 2 · 21');
    const siguiente = boton(m.el, 'Siguiente') as HTMLButtonElement;
    siguiente.focus();
    siguiente.click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}?pagina=2&tamano=20`).flush(hoja([RECHAZO], 21, 2));
    await asentar(m.f);
    expect(filas(m.el).length).toBe(1);
    expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('Página 2 de 2');
    expect(document.activeElement).toBe(boton(m.el, 'Anterior'));
  });

  it('CP-CORE-66: error del servidor en su lugar, sin detalles internos; reintentar con teclado', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${URL}?pagina=1&tamano=20`)
      .flush({ codigo: 'x', mensaje: 'NullReference' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accesos]')?.textContent).toContain(
      'problema del servidor',
    );
    expect(m.el.textContent).not.toContain('NullReference');
    expect(m.el.querySelector('[data-sin-accesos]')).toBeNull();
    expect((await violacionesAxe(m.el)).length).toBe(0);
    const reintentar = boton(m.el, 'Reintentar') as HTMLButtonElement;
    reintentar.focus();
    reintentar.click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}?pagina=1&tamano=20`).flush(hoja([ENTRADA]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accesos]')).toBeNull();
    expect(filas(m.el).length).toBe(1);
    expect(document.activeElement).toBe(m.el.querySelector('h3'));
  });

  it('un 404 dice que no existe o no hay acceso', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${URL}?pagina=1&tamano=20`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accesos]')?.textContent).toContain(
      'No existe o no tienes acceso',
    );
  });
});
