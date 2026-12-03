import { TestBed } from '@angular/core/testing';
import { INTERVALO_AVANCE_MS } from '../catalogo/importacion';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { AUT, VERSION_A, peticion } from '../../pruebas/aut';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Versiones } from './versiones';

async function montar(filas: object[] = [VERSION_A], p = ['aut.catalogo.importar'], intervalo = 5) {
  const ctl = configurar([], {}, [{ provide: INTERVALO_AVANCE_MS, useValue: intervalo }]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Versiones);
  f.detectChanges();
  if (p.includes('aut.catalogo.importar'))
    peticion(ctl, 'versiones', { pagina: '1', tamano: '50' }).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const ARCHIVO = () => new File(['x'], 'paquete-prueba.csv', { type: 'text/csv' });
function elegirArchivo(el: HTMLElement, a: File) {
  const input = el.querySelector('[data-archivo]') as HTMLInputElement;
  Object.defineProperty(input, 'files', { configurable: true, value: [a] });
  input.dispatchEvent(new Event('change'));
}

describe('Versiones del catálogo (IT-032; SPEC-AUT-001 §5.1 y §6.4, BR-AUT-005)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin permiso lo dice y no pide nada', async () => {
    const m = await montar([], ['cat.producto.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para importar el catálogo');
    m.ctl.expectNone((r) => r.url.startsWith(AUT));
  });

  it('lista las versiones con su estado en palabras y la acción que corresponde', async () => {
    const m = await montar([
      VERSION_A,
      { ...VERSION_A, id: 'v-2', numero: 2, estado: 'conErrores', filasConError: 2 },
      { ...VERSION_A, id: 'v-3', numero: 1, estado: 'activa' },
    ]);
    const t = m.el.textContent ?? '';
    expect(t).toContain('Validada: lista para activar');
    expect(t).toContain('Con errores');
    expect(t).toContain('Activa');
    expect(boton(m.el, 'Activar la versión 3')).not.toBeNull();
    // Una versión con errores o ya activa no se activa.
    expect(boton(m.el, 'Activar la versión 2')).toBeNull();
    expect(boton(m.el, 'Activar la versión 1')).toBeNull();
    expect(boton(m.el, 'Descartar la versión 1')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('cargar: multiparte con archivo y numero, sin «simular»; el resultado dice errores por fila', async () => {
    const m = await montar([]);
    elegirArchivo(m.el, ARCHIVO());
    await asentar(m.f);
    // Sin número no se envía.
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('Escribe el número de la versión');
    m.ctl.expectNone((r) => r.method === 'POST');
    escribir(campoPorEtiqueta(m.el, 'Número de versión'), '4');
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/versiones`);
    const f = q.request.body as FormData;
    expect(f.get('numero')).toBe('4');
    expect((f.get('archivo') as File).name).toBe('paquete-prueba.csv');
    expect(f.has('simular')).toBe(false);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      ...VERSION_A,
      numero: 4,
      estado: 'conErrores',
      filasConError: 150,
      errores: [
        {
          seccion: 'aplicaciones',
          fila: 7,
          columna: 'posicion',
          codigo: 'aut.paquete.valor_no_valido',
          mensaje: '',
        },
      ],
    });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
    await asentar(m.f);
    const t = m.el.textContent ?? '';
    expect(t).toContain('Con errores');
    expect(t).toContain('La fila trae un valor que no es válido');
    expect(t).toContain('Se muestran los primeros 1 errores');
  });

  it('una carga en segundo plano (202) se vigila hasta que termina', async () => {
    const m = await montar([]);
    elegirArchivo(m.el, ARCHIVO());
    escribir(campoPorEtiqueta(m.el, 'Número de versión'), '5');
    await asentar(m.f);
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${AUT}/versiones`).flush(
      {
        ...VERSION_A,
        id: 'v-9',
        numero: 5,
        estado: 'cargando',
        avance: 40,
        filasProcesadas: 100,
        totalFilas: 9000,
      },
      { status: 202, statusText: 'Accepted' },
    );
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-procesando]')).not.toBeNull();
    expect(m.el.querySelector('[data-procesando]')?.textContent).toContain('Avance: 40 %');
    await new Promise((r) => setTimeout(r, 30));
    peticion(m.ctl, 'versiones/v-9').flush({
      ...VERSION_A,
      id: 'v-9',
      numero: 5,
      estado: 'validada',
      filasProcesadas: 9000,
      totalFilas: 9000,
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-procesando]')).toBeNull();
    expect(m.el.textContent).toContain('Ya puedes activarla');
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('un error de la carga (número con otro contenido) se dice', async () => {
    const m = await montar([]);
    elegirArchivo(m.el, ARCHIVO());
    escribir(campoPorEtiqueta(m.el, 'Número de versión'), '3');
    await asentar(m.f);
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/versiones`)
      .flush({ codigo: 'aut.version.numero_con_otro_contenido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('ya existe con otro contenido');
  });

  it('activar pide confirmación, avisa que no hay retroceso y manda version', async () => {
    const m = await montar();
    boton(m.el, 'Activar la versión 3')?.click();
    await asentar(m.f);
    expect(m.ctl.match((r) => r.method === 'POST')).toEqual([]);
    expect(capa().textContent).toContain('no hay retroceso');
    boton(capa(), 'Activar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/versiones/v-1/activar`);
    expect(q.request.body).toEqual({ version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...VERSION_A, estado: 'activa' });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('activar una versión con errores: el 422 se dice y nada se da por activado', async () => {
    const m = await montar();
    boton(m.el, 'Activar la versión 3')?.click();
    await asentar(m.f);
    boton(capa(), 'Activar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/versiones/v-1/activar`)
      .flush({ codigo: 'aut.version.con_errores' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('tiene errores');
  });

  it('descartar exige el motivo y manda motivo y version', async () => {
    const m = await montar();
    boton(m.el, 'Descartar la versión 3')?.click();
    await asentar(m.f);
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    expect(capa().textContent).toContain('Escribe el motivo del descarte.');
    m.ctl.expectNone((r) => r.method === 'POST');
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'Archivo equivocado');
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/versiones/v-1/descartar`);
    expect(q.request.body).toEqual({ motivo: 'Archivo equivocado', version: 4 });
    q.flush({ ...VERSION_A, estado: 'descartada' });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('el detalle trae todos los errores paginados', async () => {
    const m = await montar([{ ...VERSION_A, estado: 'conErrores', filasConError: 130 }]);
    boton(m.el, 'Ver el detalle de la versión 3')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'versiones/v-1', { pagina: '1', tamano: '100' }).flush({
      ...VERSION_A,
      estado: 'conErrores',
      filasConError: 130,
      errores: [
        {
          seccion: 'aplicaciones',
          fila: 2,
          columna: null,
          codigo: 'aut.paquete.columna_faltante',
          mensaje: 'Falta la columna parte',
        },
      ],
    });
    await asentar(m.f);
    expect(capa().textContent).toContain('Falta la columna parte');
    expect(capa().textContent).toContain('Página 1 de 2');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  async function confirmarActivar(m: Awaited<ReturnType<typeof montar>>) {
    boton(m.el, 'Activar la versión 3')?.click();
    await asentar(m.f);
    boton(capa(), 'Activar')?.click();
    await asentar(m.f);
  }

  it('activar con un 409 relee la lista: no se opera sobre lo viejo', async () => {
    const m = await montar();
    await confirmarActivar(m);
    m.ctl
      .expectOne(`${AUT}/versiones/v-1/activar`)
      .flush(
        { codigo: 'aut.version.transicion_invalida' },
        { status: 409, statusText: 'Conflict' },
      );
    await asentar(m.f);
    expect(m.el.textContent).toContain('no es válida en el estado actual');
    peticion(m.ctl, 'versiones', { pagina: '1', tamano: '50' }).flush(
      pagina([{ ...VERSION_A, estado: 'activa' }]),
    );
    await asentar(m.f);
    expect(boton(m.el, 'Activar la versión 3')).toBeNull();
  });

  it('cargar conserva su intento: tras un corte, el reintento usa la misma clave y el mismo cuerpo (IT-054)', async () => {
    const m = await montar([]);
    const archivo = ARCHIVO();
    elegirArchivo(m.el, archivo);
    await asentar(m.f);
    escribir(campoPorEtiqueta(m.el, 'Número de versión'), '4');
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    const primera = m.ctl.expectOne(`${AUT}/versiones`);
    const clave = primera.request.headers.get('Idempotency-Key');
    expect(clave).toBeTruthy();
    primera.error(new ProgressEvent('error'));
    await asentar(m.f);
    (m.el.querySelector('[data-cargar]') as HTMLElement).click();
    await asentar(m.f);
    const segunda = m.ctl.expectOne(`${AUT}/versiones`);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    const f = segunda.request.body as FormData;
    expect(f.get('numero')).toBe('4');
    expect((f.get('archivo') as File).name).toBe('paquete-prueba.csv');
    segunda.flush({ ...VERSION_A, numero: 4, estado: 'validada' });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('activar conserva su intento: tras un corte, el reintento usa la misma clave y el mismo cuerpo', async () => {
    const m = await montar();
    await confirmarActivar(m);
    const primera = m.ctl.expectOne(`${AUT}/versiones/v-1/activar`);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.flush({}, { status: 500, statusText: 'Server Error' });
    await asentar(m.f);
    await confirmarActivar(m);
    const segunda = m.ctl.expectOne(`${AUT}/versiones/v-1/activar`);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segunda.request.body).toEqual({ version: 4 });
    segunda.flush({ ...VERSION_A, estado: 'activa' });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('activar tiene guarda de «en curso»: un segundo clic mientras responde no envía otra vez', async () => {
    const m = await montar();
    await confirmarActivar(m);
    const primera = m.ctl.expectOne(`${AUT}/versiones/v-1/activar`);
    await confirmarActivar(m);
    m.ctl.expectNone(`${AUT}/versiones/v-1/activar`);
    primera.flush({ ...VERSION_A, estado: 'activa' });
    await asentar(m.f);
    peticion(m.ctl, 'versiones').flush(pagina([]));
  });

  it('descartar con un 409 se dice y relee la lista', async () => {
    const m = await montar();
    boton(m.el, 'Descartar la versión 3')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'Archivo equivocado');
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    m.ctl
      .expectOne(`${AUT}/versiones/v-1/descartar`)
      .flush(
        { codigo: 'aut.version.transicion_invalida' },
        { status: 409, statusText: 'Conflict' },
      );
    await asentar(m.f);
    peticion(m.ctl, 'versiones', { pagina: '1', tamano: '50' }).flush(
      pagina([{ ...VERSION_A, estado: 'activa' }]),
    );
    await asentar(m.f);
    expect(boton(m.el, 'Descartar la versión 3')).toBeNull();
  });
});
