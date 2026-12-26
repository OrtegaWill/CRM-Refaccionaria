import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { CRM, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { Segmentos } from './segmentos';

// US-CRM-012 (PC3; SPEC-CRM-002 §6 punto 6). Literales copiados de `RutasDeCrm.cs` (`/segmentos`) y de
// `ReglasDeSegmentos.cs` (esquema versión 1), no de los tipos de la aplicación (L4). Datos ficticios.
const ADMINISTRAR = 'crm.oportunidad.administrar';
const LISTA = `${CRM}/segmentos?pagina=1&tamano=50`;
const ALTA = `${CRM}/segmentos`;
const CLASIFICACIONES = '/api/v1/ter/clasificaciones';

const SEGMENTO = {
  id: 'seg-1',
  nombre: 'Flotilleros',
  criterios: { version: 1, roles: ['cliente'] },
  creadoEn: '2026-12-07T10:00:00-06:00',
  version: 1,
};

async function montar(permisos = permisosCrm(ADMINISTRAR)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Segmentos);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

describe('Segmentos (US-CRM-012; SPEC-CRM-002 §6 punto 6)', () => {
  it('lista vacía: el estado dice que aún no hay segmentos y no es un error', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([]));
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.el.textContent).toContain('Aún no hay segmentos.');
    m.ctl.verify();
  });

  it('error del servidor: se muestra el aviso con reintentar y no como lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({ mensaje: 'Fallo' }, { status: 500, statusText: 'Error' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-reintentar]')).not.toBeNull();
    m.ctl.verify();
  });

  it('sin permiso de administrar: no hay lista, ni botón de alta, y no se pide nada', async () => {
    const m = await montar(permisosCrm('crm.actividad.registrar'));
    await m.esperar();
    expect(m.el.textContent).toContain('No tienes permiso para ver los segmentos');
    expect(m.el.querySelector('[data-nuevo]')).toBeNull();
    m.ctl.verify();
  });

  it('CP-SEG-10: alta sin criterios manda el cuerpo exacto y la clave de idempotencia', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([SEGMENTO]));
    await m.esperar();
    (m.el.querySelector('[data-nuevo]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === CLASIFICACIONES)
      .flush({ datos: [], pagina: 1, tamano: 200, total: 0 });
    await m.esperar();

    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Flotilleros');
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    const r = m.ctl.expectOne(ALTA);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ nombre: 'Flotilleros', criterios: { version: 1 } });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ ...SEGMENTO, id: 'seg-2', nombre: 'Flotilleros' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([SEGMENTO]));
    await m.esperar();
    m.ctl.verify();
  });

  it('axe sin violaciones con la lista cargada', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([SEGMENTO]));
    await m.esperar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    m.ctl.verify();
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await montar();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    m.ctl.expectOne(LISTA).flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/segmentos?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/segmentos?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});

describe('IT-810: el foco vuelve a quien abrió el panel aunque la lista se relea', () => {
  afterEach(() => limpiar());
  const pulsarEsc = () =>
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );

  it('IT-810 abrir un segmento desde la tabla (Enter): con la relectura en vuelo la tabla tiene el foco', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([SEGMENTO]));
    await asentar(m.f);
    const tabla = m.el.querySelector('[role="grid"]') as HTMLElement;
    tabla.focus();
    tabla.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    m.ctl.expectOne(`${CLASIFICACIONES}?pagina=1&tamano=200`).flush(pag([]));
    await asentar(m.f);
    pulsarEsc();
    await asentar(m.f);
    const relectura = m.ctl.expectOne(LISTA);
    expect(document.activeElement, 'con la relectura en vuelo, el foco no está en la tabla').toBe(
      tabla,
    );
    relectura.flush(pag([SEGMENTO]));
    await asentar(m.f);
    expect(document.activeElement, 'tras la relectura, el foco no está en la tabla').toBe(tabla);
    m.ctl.verify();
  });
});

describe('IT-810 (b): al cambiar de página, la tabla queda sin las filas anteriores mientras carga', () => {
  afterEach(() => limpiar());
  it('IT-810 (b) segmentos: otra página pide su consulta y las filas anteriores no se quedan', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([SEGMENTO]));
    await asentar(m.f);
    expect(m.el.querySelectorAll('[role="row"]')).toHaveLength(2);
    (m.f.componentInstance as unknown as { irA(n: number): void }).irA(2);
    await asentar(m.f);
    const pedida = m.ctl.expectOne(`${CRM}/segmentos?pagina=2&tamano=50`);
    expect(
      m.el.querySelectorAll('[role="row"]'),
      'con otra página en vuelo, la fila anterior sigue',
    ).toHaveLength(1);
    pedida.flush(pag([]));
    await asentar(m.f);
    m.ctl.verify();
  });
});
