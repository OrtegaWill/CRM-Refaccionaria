import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Parametros } from './parametros';

const LISTA = `${API}/core/parametros`;
const P = {
  codigo: 'ven.descuento.maximo',
  modulo: 'ven',
  descripcion: 'Descuento máximo sin autorización',
  tipo: 'entero',
  minimo: 0,
  maximo: 100,
  nivelesPermitidos: ['empresa', 'sucursal'],
  valorPorOmision: 5,
  valorEfectivo: 8,
  nivelEfectivo: 'empresa',
  valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 8, version: 3 }],
};
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const PUT = `${LISTA}/ven.descuento.maximo`;

async function conPanel() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
  const f = TestBed.createComponent(Parametros);
  f.detectChanges();
  ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([P]));
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  boton(el, 'Editar ven.descuento.maximo')?.click();
  await asentar(f);
  return { f, ctl, el };
}
const campo = (n: string) => ficha().querySelector(`#valor-${n}`);

describe('Parámetros (IT-020, alcance 5; SPEC-CORE-002 §5.1, CP-CORE-54)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista el valor efectivo y su nivel, y el panel los repite', async () => {
    const { el } = await conPanel();
    expect(el.textContent).toContain('ven.descuento.maximo');
    expect(el.textContent).toContain('Empresa');
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('8');
    expect(ficha().querySelector('[data-nivel-efectivo]')?.textContent).toContain('Empresa');
    expect(ficha().querySelectorAll('[data-nivel]')).toHaveLength(2);
  });

  it('BR-CORE-013: un decimal sin valor (nulo) se muestra con raya y deja el campo vacío', async () => {
    const sinValor = {
      ...P,
      tipo: 'decimal',
      valorPorOmision: null,
      valorEfectivo: null,
      nivelEfectivo: 'omision',
      valores: [],
    };
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([sinValor]));
    await asentar(f);
    boton(f.nativeElement as HTMLElement, 'Editar ven.descuento.maximo')?.click();
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent?.trim()).toBe('—');
    expect((campo('empresa') as HTMLInputElement).value).toBe('');
  });

  it('PUT con nivel, valor y la version de ese nivel; nunca un identificador', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '12');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nivel: 'empresa', valor: 12, version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      ...P,
      valorEfectivo: 12,
      valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 12, version: 4 }],
    });
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('12');
  });

  it('un nivel sin excepción no manda version', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('sucursal'), '7');
    boton(ficha().querySelector('[data-nivel="sucursal"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.body).toEqual({ nivel: 'sucursal', valor: 7 });
    q.flush(P);
  });

  it('valida tipo y rango en el cliente: no llama al servidor', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '150');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectNone(PUT);
    expect(ficha().textContent).toContain('no puede ser mayor que 100');
    escribir(campo('empresa'), '2.5');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectNone(PUT);
    expect(ficha().textContent).toContain('número entero');
  });

  it('quitar la excepción pide confirmación y manda valor null', async () => {
    const { f, ctl } = await conPanel();
    boton(
      ficha().querySelector('[data-nivel="empresa"]') as HTMLElement,
      'Quitar excepción',
    )?.click();
    await asentar(f);
    const alerta = document.querySelector('[role="alertdialog"]') as HTMLElement;
    boton(alerta, 'Quitar excepción')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.body).toEqual({ nivel: 'empresa', valor: null, version: 3 });
    q.flush({ ...P, valorEfectivo: 5, nivelEfectivo: 'omision', valores: [] });
    await asentar(f);
    expect(ficha().querySelector('[data-valor-nivel="empresa"]')?.textContent).toContain(
      'Sin excepción',
    );
    // Precisión 9: el nivel efectivo «omision» se muestra con su etiqueta.
    expect(ficha().querySelector('[data-nivel-efectivo]')?.textContent).toContain(
      'Valor por omisión',
    );
  });

  it('409 por versión: ofrece recargar y toma la versión vigente', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '12');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectOne(PUT).flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
    boton(ficha(), 'Recargar')?.click();
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=200&modulo=ven`).flush(
      pag([
        {
          ...P,
          valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 9, version: 7 }],
          valorEfectivo: 9,
        },
      ]),
    );
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('9');
    escribir(campo('empresa'), '10');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    expect((ctl.expectOne(PUT).request.body as { version: number }).version).toBe(7);
  });

  it('422 fuera_de_rango, nivel_no_permitido y tipo_invalido del servidor tienen su mensaje', async () => {
    const { f, ctl } = await conPanel();
    for (const [codigo, texto] of [
      ['core.parametro.fuera_de_rango', 'fuera del rango'],
      ['core.parametro.nivel_no_permitido', 'no admite una excepción'],
      ['core.parametro.tipo_invalido', 'no es del tipo'],
    ]) {
      escribir(campo('empresa'), '12');
      boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
      await asentar(f);
      ctl.expectOne(PUT).flush({ codigo }, { status: 422, statusText: 'x' });
      await asentar(f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain(texto);
    }
  });

  it('criterio 7: axe sin violaciones en la lista y en el panel', async () => {
    const { el } = await conPanel();
    expect(await violacionesAxe(el)).toEqual([]);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('Parámetros de nivel organización (IT-213; D-20, BR-CORE-013, CP-CORE-60)', () => {
  const O = {
    ...P,
    nivelesPermitidos: ['organizacion', 'empresa', 'sucursal'],
    valorEfectivo: 30,
    nivelEfectivo: 'organizacion',
    valores: [{ nivel: 'organizacion', nivelId: 'o-1', valor: 30, version: 2 }],
  };
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir() {
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([O]));
    await asentar(f);
    boton(f.nativeElement as HTMLElement, 'Editar ven.descuento.maximo')?.click();
    await asentar(f);
    return { f, ctl };
  }
  const nivel = (n: string) => ficha().querySelector(`[data-nivel="${n}"]`) as HTMLElement;

  it('muestra el valor guardado, pero no ofrece cambiarlo ni quitarlo, y lo explica', async () => {
    await abrir();
    const org = nivel('organizacion');
    expect(org.querySelector('[data-valor-nivel]')?.textContent).toContain('30');
    expect(org.querySelectorAll('input, select, button')).toHaveLength(0);
    expect(org.querySelector('[data-nivel-cerrado]')?.textContent).toContain(
      'alcance de organización',
    );
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('empresa y sucursal se siguen configurando', async () => {
    const { f, ctl } = await abrir();
    expect(campo('sucursal')).not.toBeNull();
    expect(nivel('empresa').querySelector('[data-nivel-cerrado]')).toBeNull();
    escribir(campo('empresa'), '12');
    boton(nivel('empresa'), 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.body).toEqual({ nivel: 'empresa', valor: 12 });
    q.flush(O);
  });
});

describe('Parámetros que apuntan a un registro (IT-062, punto 1; SPEC-CORE-002 §5.1)', () => {
  const A = {
    codigo: 'ven.almacen_venta',
    modulo: 'ven',
    descripcion: 'Almacén del que sale la venta',
    tipo: 'texto',
    nivelesPermitidos: ['sucursal'],
    referencia: 'inv.almacen',
    valorPorOmision: '',
    valorEfectivo: 'id-uno',
    nivelEfectivo: 'sucursal',
    valores: [{ nivel: 'sucursal', nivelId: 's-1', valor: 'id-uno', version: 2 }],
  };
  const OPCIONES = {
    datos: [
      { id: 'id-uno', nombre: 'Almacén principal (PRINCIPAL)' },
      { id: 'id-dos', nombre: 'Almacén de piso (PISO)' },
    ],
  };
  const URL_OPCIONES = `${LISTA}/ven.almacen_venta/opciones?nivel=sucursal`;
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(efectivo = 'id-uno') {
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([{ ...A, valorEfectivo: efectivo }]));
    await asentar(f);
    for (const q of ctl.match(URL_OPCIONES)) q.flush(OPCIONES);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    boton(el, 'Editar ven.almacen_venta')?.click();
    await asentar(f);
    for (const q of ctl.match(URL_OPCIONES)) q.flush(OPCIONES);
    await asentar(f);
    return { f, ctl, el };
  }

  it('la tabla y el panel muestran el nombre, nunca el identificador', async () => {
    const { el } = await abrir();
    expect(el.textContent).toContain('Almacén principal (PRINCIPAL)');
    expect(el.textContent).not.toContain('id-uno');
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('Almacén principal');
    const opciones = Array.from(ficha().querySelectorAll('select[data-referencia] option')).map(
      (o) => o.textContent?.trim(),
    );
    expect(opciones).toEqual(['Elige…', 'Almacén principal (PRINCIPAL)', 'Almacén de piso (PISO)']);
  });

  it('al guardar manda el identificador de lo elegido con la versión de su nivel', async () => {
    const { f, ctl } = await abrir();
    const select = ficha().querySelector('select[data-referencia]') as HTMLSelectElement;
    select.value = 'id-dos';
    select.dispatchEvent(new Event('change'));
    boton(ficha().querySelector('[data-nivel="sucursal"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${LISTA}/ven.almacen_venta`);
    expect(q.request.body).toEqual({ nivel: 'sucursal', valor: 'id-dos', version: 2 });
    q.flush({ codigo: 'x' }, { status: 422, statusText: 'x' });
    await asentar(f);
  });

  it('un 422 de referencia inválida se explica sin nombres internos', async () => {
    const { f, ctl } = await abrir();
    boton(ficha().querySelector('[data-nivel="sucursal"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${LISTA}/ven.almacen_venta`)
      .flush(
        { codigo: 'core.parametro.referencia_invalida', mensaje: 'x' },
        { status: 422, statusText: 'Unprocessable' },
      );
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('ya no está disponible');
  });

  it('sin nada que elegir dice qué crear y dónde, y un valor que ya no está se explica sin mostrar el identificador', async () => {
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush(pag([{ ...A, valorEfectivo: 'id-viejo', valores: [] }]));
    await asentar(f);
    for (const q of ctl.match(URL_OPCIONES)) q.flush({ datos: [] });
    await asentar(f);
    const tabla = f.nativeElement as HTMLElement;
    expect(tabla.textContent).toContain('Ya no está disponible');
    expect(tabla.textContent).not.toContain('id-viejo');
    boton(f.nativeElement as HTMLElement, 'Editar ven.almacen_venta')?.click();
    await asentar(f);
    for (const q of ctl.match(URL_OPCIONES)) q.flush({ datos: [] });
    await asentar(f);
    expect(ficha().querySelector('[data-sin-opciones]')?.textContent).toContain(
      'Existencias → Almacenes',
    );
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain(
      'Ya no está disponible',
    );
    expect(ficha().querySelector('[data-sin-nombre]')?.textContent).toContain(
      'Ya no está disponible',
    );
    expect(ficha().textContent).not.toContain('id-viejo');
  });

  it('si no se pueden leer las opciones lo dice, sin mostrar el identificador ni darlo por perdido', async () => {
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([A]));
    await asentar(f);
    const falla = () => {
      for (const q of ctl.match(URL_OPCIONES)) q.flush({}, { status: 500, statusText: 'x' });
    };
    falla();
    await asentar(f);
    const tabla = f.nativeElement as HTMLElement;
    expect(tabla.textContent).toContain('No se pudo leer el nombre');
    boton(tabla, 'Editar ven.almacen_venta')?.click();
    await asentar(f);
    falla();
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain(
      'No se pudo leer el nombre',
    );
    expect(ficha().textContent).not.toContain('id-uno');
    expect(tabla.textContent).not.toContain('id-uno');
  });
});

describe('Parámetros con buscador (IT-076; SPEC-CORE-002 §5.1, diseno-interfaz.md §4)', () => {
  const OTRO = {
    ...P,
    codigo: 'inv.conteo.dias',
    modulo: 'inv',
    descripcion: 'Días entre conteos cíclicos',
  };
  const pagina = (n: number, datos: object[]) => ({ datos, pagina: n, tamano: 200, total: 2 });
  const URL_PRIMERA = `${LISTA}?pagina=1&tamano=50`;
  const TODAS = (n: number) => `${LISTA}?pagina=${n}&tamano=200`;
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function lista() {
    const ctl = configurar([], { banderas: { core002: true } });
    await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
    const f = TestBed.createComponent(Parametros);
    f.detectChanges();
    ctl.expectOne(URL_PRIMERA).flush({ datos: [P], pagina: 1, tamano: 50, total: 2 });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const caja = el.querySelector('input[type="search"]') as HTMLInputElement;
    return { f, ctl, el, caja };
  }
  async function buscar(texto: string) {
    const s = await lista();
    escribir(s.caja, texto);
    await asentar(s.f);
    s.ctl.expectOne(TODAS(1)).flush(pagina(1, [P]));
    await asentar(s.f);
    s.ctl.expectOne(TODAS(2)).flush(pagina(2, [OTRO]));
    await asentar(s.f);
    return s;
  }
  const enter = (caja: HTMLInputElement) =>
    caja.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));

  it('busca por nombre sin acentos ni mayúsculas en todas las páginas, no solo en la visible', async () => {
    const { el } = await buscar('DIAS ENTRE');
    expect(el.textContent).toContain('inv.conteo.dias');
    expect(el.textContent).not.toContain('ven.descuento.maximo');
    expect(el.querySelector('[data-coincidencias]')?.textContent).toContain('1 parámetro');
    expect(el.querySelector('app-pie-paginacion')).toBeNull();
  });

  it('busca por código y seguir escribiendo no vuelve a pedir la lista', async () => {
    const { f, ctl, el, caja } = await buscar('ven.');
    expect(el.textContent).toContain('ven.descuento.maximo');
    expect(el.textContent).not.toContain('inv.conteo.dias');
    escribir(caja, 'conteo');
    await asentar(f);
    ctl.expectNone(() => true);
    expect(el.textContent).toContain('inv.conteo.dias');
    expect(el.textContent).not.toContain('ven.descuento.maximo');
  });

  it('respeta el filtro de módulo al buscar', async () => {
    const { f, ctl, el } = await buscar('dias');
    (el.querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
    await asentar(f);
    Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
      .find((o) => o.textContent?.trim() === 'INV')
      ?.click();
    await asentar(f);
    ctl
      .expectOne(`${TODAS(1)}&modulo=inv`)
      .flush({ datos: [OTRO], pagina: 1, tamano: 200, total: 1 });
    await asentar(f);
    expect(el.textContent).toContain('inv.conteo.dias');
  });

  it('sin coincidencias lo dice, y borrar la búsqueda regresa a la lista paginada', async () => {
    const { f, ctl, el } = await buscar('zzzz');
    expect(el.textContent).toContain('Ningún parámetro coincide');
    boton(el, 'Borrar búsqueda')?.click();
    await asentar(f);
    ctl.expectOne(URL_PRIMERA).flush(pag([P]));
    await asentar(f);
    expect(el.querySelector('app-pie-paginacion')).not.toBeNull();
    expect(el.textContent).toContain('ven.descuento.maximo');
  });

  it('una respuesta tardía de la búsqueda no pisa la lista cuando ya se borró el texto', async () => {
    const { f, ctl, el, caja } = await lista();
    escribir(caja, 'conteo');
    await asentar(f);
    const tardia = ctl.expectOne(TODAS(1));
    escribir(caja, '');
    await asentar(f);
    ctl.expectOne(URL_PRIMERA).flush(pag([P]));
    await asentar(f);
    tardia.flush({ datos: [OTRO], pagina: 1, tamano: 200, total: 1 });
    await asentar(f);
    expect(el.textContent).toContain('ven.descuento.maximo');
    expect(el.textContent).not.toContain('inv.conteo.dias');
  });

  it('si falla la lectura completa lo dice y Reintentar la vuelve a pedir', async () => {
    const { f, ctl, el, caja } = await lista();
    escribir(caja, 'conteo');
    await asentar(f);
    ctl.expectOne(TODAS(1)).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    boton(el, 'Reintentar')?.click();
    await asentar(f);
    ctl.expectOne(TODAS(1)).flush({ datos: [OTRO], pagina: 1, tamano: 200, total: 1 });
    await asentar(f);
    expect(el.textContent).toContain('inv.conteo.dias');
  });

  it('teclado: Alt+B enfoca el buscador, Enter abre la única coincidencia y Escape borra', async () => {
    const { f, ctl, el, caja } = await buscar('conteo');
    document.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'b', code: 'KeyB', altKey: true, bubbles: true }),
    );
    expect(document.activeElement).toBe(caja);
    enter(caja);
    await asentar(f);
    expect(ficha().textContent).toContain('Días entre conteos cíclicos');
    expect(await violacionesAxe(el)).toEqual([]);
    boton(ficha().closest('[role="dialog"]') ?? ficha(), 'Cerrar')?.click();
    await asentar(f);
    ctl.expectOne(TODAS(1)).flush({ datos: [OTRO], pagina: 1, tamano: 200, total: 1 });
    await asentar(f);
    expect(el.textContent).toContain('inv.conteo.dias');
    caja.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await asentar(f);
    expect(caja.value).toBe('');
    ctl.expectOne(URL_PRIMERA).flush(pag([P]));
  });

  it('Enter con varias coincidencias no abre ninguna', async () => {
    const { f, caja } = await buscar('s');
    enter(caja);
    await asentar(f);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });
});
