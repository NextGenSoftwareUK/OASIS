// Controlled NFT mint and delivery replies only: no consensus client, SDK submission or network.
let input='';for await(const chunk of process.stdin)input+=chunk;
const {action,request}=JSON.parse(input);
if(request.sender!=='0.0.1001'||request.privateKey!=='test-only-explicit'||request.tokenId!=='0.0.3001'||request.memo!=='mint memo')
 throw new Error('Original NFT intent changed');
if(action==='nftMint'){
 if(request.recipient!=='0.0.1001'||request.metadata?.length!==1||request.metadata[0]!=='https://example.invalid/original.json')
  throw new Error('Original NFT mint intent changed');
 process.stdout.write(JSON.stringify({transactionId:request.transactionId,status:'SUCCESS',serials:['1']}));
}else if(action==='nftTransfer'){
 if(request.recipient!=='0.0.2002'||request.serials?.length!==1||request.serials[0]!=='1')
  throw new Error('The NFT was delivered to an account other than the linked recipient');
 process.stdout.write(JSON.stringify({transactionId:request.transactionId,status:'SUCCESS'}));
}else throw new Error('Unexpected fixture action '+action);
