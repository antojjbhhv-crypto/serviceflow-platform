export type Dashboard = {
  customers: number;
  assets: number;
  openRequests: number;
  activeWorkOrders: number;
  completedWorkOrders: number;
  totalRepairCost: number;
};

export type Customer = {
  id: string;
  branchId: string;
  name: string;
  contactPerson: string;
  phone: string;
  email: string;
  address: string;
  status: string;
  createdAt: string;
};

export type Asset = {
  id: string;
  customerId: string;
  customerName: string;
  name: string;
  manufacturer: string;
  modelName: string;
  serialNumber: string;
  location: string;
  status: string;
};

export type ServiceRequest = {
  id: string;
  number: string;
  customerId: string;
  customerName: string;
  assetId: string;
  assetName: string;
  description: string;
  priority: string;
  status: string;
  createdAt: string;
};

export type WorkOrder = {
  id: string;
  number: string;
  serviceRequestId: string;
  requestNumber: string;
  customerName: string;
  assetName: string;
  technicianId: string | null;
  technicianName: string;
  status: string;
  diagnosis: string;
  repairResult: string;
  laborCost: number;
  partsCost: number;
  totalCost: number;
  estimateDecision: string;
  createdAt: string;
};

export type Technician = {
  id: string;
  displayName: string;
  branchId: string | null;
};

export type Part = {
  id: string;
  sku: string;
  name: string;
  unit: string;
  unitPrice: number;
  isActive: boolean;
};

export type Reservation = {
  id: string;
  workOrderId: string;
  partSku: string;
  partName: string;
  quantity: number;
  status: string;
  externalReservationId: string;
};

export type AuditLog = {
  id: string;
  action: string;
  entityType: string;
  entityId: string;
  details: string;
  createdAt: string;
};


export type EquipmentCategory = {
  id: string;
  parentId: string | null;
  code: string;
  name: string;
  isActive: boolean;
};

export type EquipmentModel = {
  id: string;
  categoryId: string;
  manufacturer: string;
  modelName: string;
  specifications: string | null;
  isActive: boolean;
};
