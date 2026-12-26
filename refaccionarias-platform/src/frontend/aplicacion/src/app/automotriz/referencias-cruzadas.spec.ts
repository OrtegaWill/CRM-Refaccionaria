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
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { AUT, CRUCE_A, configurarAut, peticion } from '../../pruebas/aut';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ReferenciasCruzadas } from './referencias-cruzadas';

async function montar(p = ['aut.compatibilidad.revisar'], filas: object[] = [CRUCE_A]) {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ReferenciasCruzadas);
  f.detectChanges();
  if (p.includes('aut.compatibilidad.revisar'))
    peticion(ctl, 'referencias-cruzadas', { pagina: '1', tamano: '50', estado: 'vigente' }).flush(
      pagina(filas),
    );
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const enviar = (el: Element) =>
  (el.querySelector('form') as HTMLFormElement).dispatchEvent(
    new Event('submit', { cancelable: true }),
  );

describe('Referencias cruzadas (IT-032; SPEC-AUT-001 §5.1, BR-AUT-004)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin permiso lo dice y no pide nada', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para administrar referencias cruzadas');
    m.ctl.expectNone((r) => r.url.startsWith(AUT));
  });

  it('la sustitución dice quién sustituye a quién; la equivalencia, que vale en los dos sentidos', async () => {
    const m = await montar(undefined, [
      CRUCE_A,
      { ...CRUCE_A, id: 'rc-2', tipo: 'equivalente', direccion: 'bidireccional' },
    ]);
    const t = m.el.textContent ?? '';
    expect(t).toContain('DEST-002 sustituye a ORIG-001');
    expect(t).toContain('Equivalente (ambos sentidos)');
  });

  it('buscar por número y filtrar por tipo van al servidor', async () => {
    const m = await montar();
    escribir(m.el.querySelector('ui-busqueda input'), 'orig 001');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    peticion(m.ctl, 'referencias-cruzadas', { numero: 'orig 001' }).flush(pagina([CRUCE_A]));
    await asentar(m.f);
  });

  it('IT-870: «Todas» en «Estado de la referencia» pide estado=todos y una retirada ofrece Reactivar', async () => {
    const m = await montar();
    const opcion = (grupo: string, t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>(`[aria-label="${grupo}"] [role="radio"]`)).find(
        (r) => (r.textContent ?? '').trim().startsWith(t),
      );
    expect(opcion('Estado de la referencia', 'Todas')).toBeTruthy();
    opcion('Estado de la referencia', 'Todas')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'referencias-cruzadas', { estado: 'todos' }).flush(
      pagina([{ ...CRUCE_A, id: 'rc-9', estado: 'retirada', version: 2 }]),
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-cambiar-estado]')?.textContent).toContain('Reactivar');
  });

  it('alta: cuerpo exacto con Idempotency-Key, y el error del servidor en su lugar', async () => {
    const m = await montar();
    boton(m.el, 'Nueva referencia')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Número de origen'), 'AB-1');
    escribir(campoPorEtiqueta(capa(), 'Número de destino'), 'CD-2');
    await elegirOpcion(() => asentar(m.f), capa(), 'Tipo', 'Sustitución');
    expect(capa().querySelector('[data-direccion]')?.textContent).toContain(
      'CD-2 sustituye a AB-1',
    );
    escribir(campoPorEtiqueta(capa(), 'Fuente'), 'Fuente de prueba');
    enviar(capa());
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/referencias-cruzadas`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      numeroOrigen: 'AB-1',
      numeroDestino: 'CD-2',
      tipo: 'sustitucion',
      fuente: 'Fuente de prueba',
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'aut.referencia.ciclo_de_sustitucion' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().textContent).toContain('daría un ciclo');
  });

  it('retirar: PUT con estado retirada y version, tras confirmar', async () => {
    const m = await montar();
    boton(m.el, 'Retirar la referencia ORIG-001 y DEST-002')?.click();
    await asentar(m.f);
    boton(capa(), 'Retirar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/referencias-cruzadas/rc-1`);
    expect(q.request.body).toEqual({ estado: 'retirada', version: 2 });
    q.flush({ ...CRUCE_A, estado: 'retirada' });
    await asentar(m.f);
    peticion(m.ctl, 'referencias-cruzadas', { estado: 'vigente' }).flush(pagina([]));
  });

  it('editar manda solo nota o fuente que cambió, y los extremos no se editan', async () => {
    const m = await montar();
    boton(m.el, 'Editar la referencia ORIG-001 y DEST-002')?.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(capa(), 'Número de origen')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(capa(), 'Nota'), 'Nota nueva');
    enviar(capa());
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/referencias-cruzadas/rc-1`);
    expect(q.request.body).toEqual({ nota: 'Nota nueva', version: 2 });
    q.flush(CRUCE_A);
    await asentar(m.f);
    peticion(m.ctl, 'referencias-cruzadas', { estado: 'vigente' }).flush(pagina([]));
  });

  it('axe, con la lista y el formulario', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Nueva referencia')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
