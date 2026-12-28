# Requirements

- REQ-1 (unwanted): If the commit of the transaction fails with a temporary error, then the autheo unit of work shall throw that error from SaveChangesAsync.
- REQ-2 (unwanted): If the commit of the transaction fails, then the autheo unit of work shall store no row of that transaction.
- REQ-3 (event): When SaveChangesAsync is called, the autheo unit of work shall make exactly one commit attempt.
- REQ-4 (unwanted): If the commit of the unit of work fails, then the autheo inbox unit of work shall throw the error from CommitAsync.
- REQ-5 (event): When a commit succeeds or fails, the autheo unit of work shall release its transaction.
