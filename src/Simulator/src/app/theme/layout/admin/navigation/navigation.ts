export interface NavigationItem {
  id: string;
  title: string;
  type: 'item' | 'collapse' | 'group';
  translate?: string;
  icon?: string;
  hidden?: boolean;
  url?: string;
  classes?: string;
  exactMatch?: boolean;
  external?: boolean;
  target?: boolean;
  breadcrumbs?: boolean;
  badge?: {
    title?: string;
    type?: string;
  };
  children?: NavigationItem[];
}

export const NavigationItems: NavigationItem[] = [
  {
    id: 'overview',
    title: 'Overview',
    type: 'group',
    icon: 'icon-group',
    children: [{ id: 'dashboard', title: 'Dashboard', type: 'item', url: '/dashboard', icon: 'feather icon-home' }]
  },
  {
    id: 'simulator',
    title: 'Simulator',
    type: 'group',
    icon: 'icon-group',
    children: [
      { id: 'devices', title: 'Devices', type: 'item', url: '/devices', icon: 'feather icon-tablet' },
      { id: 'fleet', title: 'Fleet Control', type: 'item', url: '/fleet', icon: 'feather icon-sliders' },
      { id: 'users', title: 'Users', type: 'item', url: '/users', icon: 'feather icon-users' },
      { id: 'terminal', title: 'Punch Terminal', type: 'item', url: '/terminal', icon: 'feather icon-user-check' },
      { id: 'scenarios', title: 'Scenarios', type: 'item', url: '/scenarios', icon: 'feather icon-layers' },
      { id: 'access-control', title: 'Access Control', type: 'item', url: '/access-control', icon: 'feather icon-lock' }
    ]
  },
  {
    id: 'integration',
    title: 'Integration',
    type: 'group',
    icon: 'icon-group',
    children: [{ id: 'protocol', title: 'Protocol', type: 'item', url: '/protocol', icon: 'feather icon-repeat' }]
  },
  {
    // Theme reference pages, kept for copying markup while building the simulator screens.
    id: 'ui-kit',
    title: 'UI Kit (reference)',
    type: 'group',
    icon: 'icon-group',
    children: [
      {
        id: 'basic',
        title: 'Components',
        type: 'collapse',
        icon: 'feather icon-box',
        children: [
          { id: 'button', title: 'Button', type: 'item', url: '/component/button' },
          { id: 'badges', title: 'Badges', type: 'item', url: '/component/badges' },
          { id: 'breadcrumb-pagination', title: 'Breadcrumb & Pagination', type: 'item', url: '/component/breadcrumb-paging' },
          { id: 'collapse', title: 'Collapse', type: 'item', url: '/component/collapse' },
          { id: 'tabs-pills', title: 'Tabs & Pills', type: 'item', url: '/component/tabs-pills' },
          { id: 'typography', title: 'Typography', type: 'item', url: '/component/typography' }
        ]
      },
      { id: 'forms', title: 'Forms', type: 'item', url: '/forms', classes: 'nav-item', icon: 'feather icon-file-text' },
      { id: 'tables', title: 'Tables', type: 'item', url: '/tables', classes: 'nav-item', icon: 'feather icon-server' }
    ]
  }
];
