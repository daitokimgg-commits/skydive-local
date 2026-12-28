"""Run from project root, after placing the pinned ruBERT files under work/training/base."""
from pathlib import Path
import json, shutil, random, time, sys
import numpy as np
import torch
from torch import nn
from transformers import BertModel, BertTokenizerFast
from phrases import examples

sys.stdout.reconfigure(encoding="utf-8")
torch.manual_seed(896)
torch.set_num_threads(5)
random.seed(896)
base=Path("work/training/base")
dst=Path("Skydive/Assets")
from office_examples import more
train,test=more(*examples())
labels=sorted(set(x[1] for x in train))
tok=BertTokenizerFast.from_pretrained(str(base),local_files_only=True,do_lower_case=False)
def encode(rows):
    a=tok([x[0] for x in rows],truncation=True,max_length=48,padding=True,return_offsets_mapping=True,return_tensors='pt')
    bounds=torch.tensor([[x[2],x[3]] for x in rows])[:,None]
    offsets=a.offset_mapping
    slot=((offsets[:,:,0]>=bounds[:,:,0]) & (offsets[:,:,1]<=bounds[:,:,1])).long()
    slot[(a.attention_mask==0) | (bounds[:,:,0]<0) | (offsets[:,:,1]==0)]=-100
    return a.input_ids,a.attention_mask,torch.tensor([labels.index(x[1]) for x in rows]),slot

class Model(nn.Module):
    def __init__(self):
        super().__init__()
        self.net=BertModel.from_pretrained(str(base),local_files_only=True,add_pooling_layer=False,attn_implementation="eager")
        self.drop=nn.Dropout(0.16)
        self.action=nn.Linear(624,len(labels))
        self.target=nn.Linear(312,2)
    def forward(self,ids,mask):
        h=self.net(ids,mask).last_hidden_state
        m=mask[:,:,None].float()
        mean=(h*m).sum(1)/m.sum(1)
        return self.action(self.drop(torch.cat([h[:,0],mean],1))),self.target(self.drop(h))
def run():
    data=encode(train)
    print('train',len(train),data[0].shape,labels,flush=True)
    model=Model()
    seed=base.parent/'checkpoint30.pt'
    if seed.exists() and 'export' not in sys.argv:
        previous=torch.load(seed,weights_only=True)
        old_labels=(base.parent/'baseline.labels').read_text(encoding="utf-8").splitlines()
        state=model.state_dict()
        for key in state:
            if key.startswith("action."):
                for j,label in enumerate(old_labels):
                    if label in labels:state[key][labels.index(label)]=previous[key][j]
            elif key in previous and state[key].shape==previous[key].shape:state[key]=previous[key]
        model.load_state_dict(state)
    model.net.embeddings.requires_grad_(False)
    model.net.encoder.layer[0].requires_grad_(False)
    opt=torch.optim.AdamW([{'params':model.net.parameters(),'lr':1.4e-4},{'params':[*model.action.parameters(),*model.target.parameters()],'lr':.0018}])
    epochs=5
    batches=(len(train)+47)//48
    scheduler=torch.optim.lr_scheduler.LinearLR(opt,start_factor=1.,end_factor=.16,total_iters=batches*epochs)
    criterion=nn.CrossEntropyLoss()
    tokenloss=nn.CrossEntropyLoss(weight=torch.tensor([1.,2.]))
    start=time.monotonic()
    weights=base.parent/'checkpoint31.pt'
    if 'export' not in sys.argv:
        for epoch in range(epochs):
            model.train()
            correct=0
            for i,idx in enumerate(torch.randperm(len(train)).split(48)):
                ids,mask,actual,slot=[x[idx] for x in data]
                n=int(mask.sum(1).max())
                opt.zero_grad(set_to_none=True)
                res,tgt=model(ids[:,:n],mask[:,:n])
                loss=criterion(res,actual)
                if (slot[:,:n]>=0).any():loss=loss+.4*tokenloss(tgt.reshape(-1,2),slot[:,:n].reshape(-1))
                loss.backward()
                nn.utils.clip_grad_norm_(model.parameters(),1.)
                opt.step()
                scheduler.step()
                correct+=int((res.argmax(-1)==actual).sum())
                if (i+1)%25==0:print(epoch,i+1,round(loss.item(),3),round(time.monotonic()-start),flush=True)
            print(epoch,'training',correct,len(train),flush=True)
            torch.save(model.state_dict(),weights)
    model.load_state_dict(torch.load(weights,weights_only=True))
    model.eval()
    ids,mask,actual,_=encode(test)
    raw=base.parent/'raw.onnx'
    torch.onnx.export(model,(ids[:1],mask[:1]),str(raw),input_names=['ids','mask'],output_names=['intent','slot'],dynamic_axes={k:{0:'batch',1:'words'} for k in ('ids','mask','slot')}|{'intent':{0:'batch'}},opset_version=17,dynamo=False)
    from onnxruntime.quantization import quantize_dynamic,QuantType
    import onnxruntime as ort
    quantize_dynamic(str(raw),str(dst/'intent.onnx'),weight_type=QuantType.QInt8,op_types_to_quantize=['MatMul','Gather'])
    shutil.copyfile(base/'vocab.txt',dst/'intent.vocab')
    (dst/'intent.labels').write_text('\n'.join(labels),encoding='utf-8')
    opts=ort.SessionOptions()
    opts.intra_op_num_threads=2
    sess=ort.InferenceSession(str(dst/'intent.onnx'),opts,providers=['CPUExecutionProvider'])
    times=[]
    checks=[]
    for i,(query,kind,_,_) in enumerate(test):
        n=int(mask[i].sum())
        inp={'ids':ids[i:i+1,:n].numpy(),'mask':mask[i:i+1,:n].numpy()}
        t=time.perf_counter()
        out=sess.run(None,inp)
        times.append(round((time.perf_counter()-t)*1000,3))
        pred=labels[int(out[0].argmax())]
        checks.append((kind,pred,round(float(torch.tensor(out[0]).softmax(1).max()),4),query))
    print("holdout",sum(x[0]==x[1] for x in checks),len(checks),"ms",np.percentile(times,[50,95]))
    (base.parent/'checks.json').write_text(json.dumps(checks,indent=2,ensure_ascii=False),encoding='utf-8')
    (base.parent/'holdout.tsv').write_text('\n'.join(x[0]+'\t'+x[-1] for x in checks),encoding='utf-8')
if __name__=='__main__': run()
