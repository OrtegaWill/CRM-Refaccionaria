import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Clasificaciones } from '../catalogo/clasificaciones';
import { Conceptos } from '../catalogo/conceptos';
import { Listas } from '../catalogo/listas';
import { ClasificacionesTer } from '../terceros/clasificaciones-ter';
import { Terceros } from '../terceros/terceros';
import { Unidades } from '../terceros/unidades';
import {
  API,
  asentar,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';

const NO_ADMITIDO =
  'Esta PC no abre ese módulo. Úsalo desde otra PC de la sucursal o pide al administrador que cambie el tipo de esta PC.';

interface Caso {
  nombre: string;
  componente: Type<unknown>;
  permiso: string[];
  lista: string;
}

const CASOS: Caso[] = [
  {
    nombre: 'Unidades',
    componente: Unidades,
    permiso: ['ter.unidad.administrar'],
    lista: `${API}/ter/unidades?pagina=1&tamano=50&estado=activa`,
  },
  {
    nombre: 'Terceros',
    componente: Terceros,
    permiso: ['ter.tercero.consultar'],
    lista: `${API}/ter/terceros?pagina=1&tamano=50`,
  },
  {
    nombre: 'Clasificaciones de clientes',
    componente: ClasificacionesTer,
    permiso: ['ter.tercero.consultar'],
    lista: `${API}/ter/clasificaciones?pagina=1&tamano=50`,
  },
  {
    nombre: 'Conceptos',
    componente: Conceptos,
    permiso: ['cat.producto.consultar'],
    lista: `${API}/cat/conceptos?pagina=1&tamano=50`,
  },
  {
    nombre: 'Clasificaciones del catálogo',
    componente: Clasificaciones,
    permiso: ['cat.producto.consultar'],
    lista: `${API}/cat/categorias?pagina=1&tamano=50`,
  },
  {
    nombre: 'Listas de precios',
    componente: Listas,
    permiso: ['cat.precio.consultar'],
    lista: `${API}/cat/listas-precio?pagina=1&tamano=50`,
  },
];

/** IT-029 C4: un 403 jamás se pinta como «todavía no hay datos»; dice qué pasó. */
describe('Un error al listar nunca se muestra como lista vacía (IT-029 C4)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it.each(CASOS)(
    '$nombre: el 403 modulo_no_admitido dice que esta PC no abre el módulo',
    async (c) => {
      const ctl = configurar();
      await conSesion(ctl, permisos(...c.permiso));
      const f = TestBed.createComponent(c.componente);
      f.detectChanges();
      await asentar(f);
      for (const q of ctl.match(() => true)) {
        if (q.request.urlWithParams === c.lista)
          q.flush(
            { codigo: 'syn.dispositivo.modulo_no_admitido' },
            { status: 403, statusText: 'x' },
          );
        else q.flush(pagina([]));
      }
      await asentar(f);
      const el = f.nativeElement as HTMLElement;
      expect(el.querySelector('[data-error]')?.textContent).toContain(NO_ADMITIDO);
      expect(el.textContent).not.toMatch(/Todavía no hay|No hay |Ningún|Ninguna/);
      expect(el.querySelector('ui-tabla')).toBeNull();
    },
  );
});
