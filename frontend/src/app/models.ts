export interface LoginResponse {
  token: string;
  expiresAtUtc: string;
  userId: number;
  username: string;
  fullName: string;
  role: string;
}

export interface WalletBalance {
  walletId: number;
  userId: number;
  username: string;
  fullName: string;
  balance: number;
  status: string;
}

export interface TransactionResult {
  transactionId: number;
  requestId: string;
  type: string;
  amount: number;
  senderId: number;
  senderUsername: string;
  receiverId: number;
  receiverUsername: string;
  createdAtUtc: string;
  senderBalance: number;
  receiverBalance: number;
  isDuplicate: boolean;
}

export interface Recipient {
  userId: number;
  username: string;
  fullName: string;
}

export interface HistoryItem {
  id: number;
  requestId: string;
  type: string;
  direction: string;
  amount: number;
  senderId: number;
  senderUsername: string;
  receiverId: number;
  receiverUsername: string;
  createdAtUtc: string;
}

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
